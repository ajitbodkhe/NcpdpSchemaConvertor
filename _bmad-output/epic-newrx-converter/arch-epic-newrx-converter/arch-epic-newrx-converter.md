---
title: "NewRx Converter (SCRIPT 2017071 to 2023011) — Epic Technical Design"
template: arch-epic
label: "Epic Technical Design"
version: 1.1.0
category: delivery
status: final
sources: ["_bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd", "samples/2017071/newrx-sample.xml", "samples/2023011/newrx-sample.xml", "samples/2023011/newrx-with-gender-identity.xml", ".gitignore"]
companions: ["contract.yaml"]
created: "2026-12-19"
updated: "2026-12-20"
---
# NewRx Converter (SCRIPT 2017071 to 2023011) — Epic Technical Design

## Table of Contents

- [Context and inherited spine](#context-and-inherited-spine) — paradigm, boundaries, what the PRD fixes
- [Codebase grounding](#codebase-grounding) — what is in the repo today
- [Story seam contracts](#story-seam-contracts) — conversion result, mapping files, HTTP API
- [Data schema and migrations](#data-schema-and-migrations) — mapping configuration files on disk
- [Component and state flows](#component-and-state-flows) — conversion pipeline, editor save
- [Invariants and decisions](#invariants-and-decisions) — AD-1 to AD-14
- [Stack](#stack) — pinned versions
- [Spine impact and deferred](#spine-impact-and-deferred) — what `bmad-build` decides
- [Open questions](#open-questions) — D1 wording, real schemas

## Context and inherited spine

**Driving documents.** [Epic PRD](../prd-epic-newrx-converter/prd-epic-newrx-converter.md) (status final). No parent PRD and no parent `arch-spine`: this epic is standalone, so this document sets the paradigm, boundaries and stack inline.

**Targets.** Correct conversion (OKR-1) at **Good**; generic engine (OKR-2) at **Passable**.

**Invariants this design must hold.** Valid or nothing (INV-1), config only (INV-2), never invent data (INV-3), no silent loss (INV-4).

**Paradigm.** One C# class library holds all conversion logic. Two thin hosts call it: a local Azure Functions HTTP API and the xUnit test suite. A React + TypeScript web app talks only to the HTTP API.

**Operational boundary.** Everything runs on the developer's machine: `func start` for the API, `npm run dev` for the web app. No Azure deployment, no login, no database, no conversion history (PRD out of scope).

**Telemetry hook.** The PRD signal is the test run (REQ-23, REQ-24): `dotnet test` locally and in CI on each push. The API writes one log line per conversion (outcome, transaction, direction, reason codes) through the Functions `ILogger`. No other telemetry.

```mermaid
flowchart LR
  subgraph Browser
    W[web/ — React + TS test bench and mapping editor]
  end
  subgraph Local machine
    V[Vite dev server :5173] -- proxy /api --> F[Ncpdp.Converter.Api — Azure Functions :7071]
    F --> C[Ncpdp.Converter — class library]
    T[Ncpdp.Converter.Tests — xUnit] --> C
    C -- reads --> S[(schemas/)]
    C -- reads --> M[(mappings/)]
    F -- reads/writes --> M
    F -- reads --> X[(samples/)]
  end
  W --> V
```

## Codebase grounding

The repository holds no application code yet (two commits: BMAD setup, Epic PRD). Inspected assets this epic builds on:

| Asset | What it fixes for the design |
|---|---|
| [`schemas/2017071/newrx.xsd`](../../../schemas/2017071/newrx.xsd), [`schemas/2023011/newrx.xsd`](../../../schemas/2023011/newrx.xsd) | Both versions use the **same** target namespace `http://www.ncpdp.org/schema/SCRIPT`. The engine must keep one schema set per version, never one combined set (AD-8). |
| Same XSDs, `Message` attributes | **Five** version attributes (`DatatypesVersion`, `TransportVersion`, `TransactionVersion`, `StructuresVersion`, `ECLVersion`) plus `TransactionDomain="SCRIPT"`. |
| Same XSDs, `Body` | `Body` holds exactly one child; its local name is the transaction (`NewRx`). |
| 2023011 XSD, `PrescriberPartyType` | D4 applies to the prescriber only. `Pharmacy` keeps `NCPDPID` and `BusinessName` in both versions. |
| [`samples/`](../../../samples/) | One NewRx per version, differing only by D1–D3 (corrected 2026-12-20), plus `2023011/newrx-with-gender-identity.xml` for the D2 drop warning. All three pass `xmllint` against their schema. |
| [`docs/schema-differences.md`](../../../docs/schema-differences.md) | D1–D5 rules. Verified with `xmllint`: the 2017071 sample fails the 2023011 schema only on `Gender` and `DEASchedule`. |
| [`.gitignore`](../../../.gitignore) | Already expects Vite (`node_modules/`, `dist/`) and .NET Functions (`bin/`, `obj/`, `local.settings.json`). |

Target layout (new):

```
src/Ncpdp.Converter/          class library: pipeline, mapping loader, schema cache
src/Ncpdp.Converter.Api/      Azure Functions (isolated worker), HTTP triggers only
tests/Ncpdp.Converter.Tests/  xUnit: fixture runner, config-only check
tests/fixtures/               one folder per test case (AD-12)
mappings/                     mapping configuration (AD-3)
web/                          Vite + React + TypeScript
NcpdpSchemaConvertor.sln
```

## Story seam contracts

Three contracts are shared by more than one story. Each story must use them exactly as written here.

### 1. Conversion result (S1–S3, used by library, API and web)

C# records in `Ncpdp.Converter`, serialized with camelCase JSON. TypeScript mirrors them in `web/src/api/types.ts`. Canonical form: [`contract.yaml`](contract.yaml) (OpenAPI 3.1).

```csharp
public sealed record ConversionResult(
    Outcome Outcome,                    // Converted | CannotConvert
    string? SourceVersion,              // null only when it could not be read
    string TargetVersion,
    string? Transaction,                // e.g. "NewRx"; null when it could not be read
    string? Xml,                        // Converted: the converted message. CannotConvert: an NCPDP Error message (AD-14); null only for MalformedXml
    IReadOnlyList<Warning> Warnings,    // empty when CannotConvert
    IReadOnlyList<Reason> Reasons);     // empty when Converted

public sealed record Warning(string Code, string Path, string Message);   // Code: "ElementDropped"; Path: absolute path in the INPUT message

public sealed record Reason(
    ReasonCode Code, string Message,
    int? Line = null, int? Column = null,   // position in the input, or in the serialized output for OutputSchemaInvalid
    string? Path = null,                    // element path, e.g. /Message/Body/NewRx/Prescriber/NonVeterinarian/Identification
    string? File = null, string? Rule = null);  // set for ConfigInvalid
```

| `ReasonCode` | Raised by | REQ |
|---|---|---|
| `MalformedXml` | parser error, with line and column | REQ-03 |
| `UnsupportedVersion` | version not in the supported list | REQ-04 |
| `InconsistentVersion` | version attributes missing or not all equal (AD-7) | REQ-04 |
| `InputSchemaInvalid` | one per source-schema error | REQ-05 |
| `NoMapping` | no transaction file for this transaction and direction | REQ-07 |
| `ConfigInvalid` | mapping file cannot be read or is invalid; names file and rule | REQ-08 |
| `OutputSchemaInvalid` | one per target-schema error | REQ-13 |

The web app shows the literal text **Can not convert** when `outcome` is `cannotConvert`, with the reasons list and the Error message XML.

**NCPDP Error message (AD-14).** For every `cannotConvert` result with a known source version, `Xml` holds a SCRIPT Error message in that version. Its body follows the user-given shape:

```xml
<Body>
  <Error>
    <ErrorCode>900</ErrorCode>
    <DescriptionCode>3000</DescriptionCode>
    <ErrorDescription>Prescriber NPI is required in 2023011 (/Message/Body/NewRx/Prescriber/NonVeterinarian/Identification)</ErrorDescription>
  </Error>
</Body>
```

The element names and codes come from `mappings/error-template.xml` and the `errorCodes` table in `envelope.json`, not from C# (AD-6).

### 2. Mapping configuration files (S1, S2, S4)

See [Data schema and migrations](#data-schema-and-migrations). The engine reads these files; the editor writes them. Both use the same C# records for validation (AD-3).

### 3. HTTP API (S1, S4, external clients in UJ-5)

Route prefix `/api`. Full shapes in [`contract.yaml`](contract.yaml).

| Method and route | Body → response | Story / REQ |
|---|---|---|
| `POST /api/convert` | `{ xml, targetVersion? }` → `ConversionResult` | S1 / REQ-15, REQ-16 |
| `POST /api/detect` | `{ xml }` → `{ sourceVersion, transaction, reasons }` | S1 / REQ-17 |
| `GET /api/versions` | → `["2017071","2023011"]` | S1 |
| `GET /api/samples` | → `[{ id, version, fileName }]` | S1 / REQ-22 |
| `GET /api/samples/{id}` | → sample XML as `application/xml` | S1 / REQ-22 |
| `GET /api/mappings` | → `[{ id, direction, kind, name }]` | S4 / REQ-18 |
| `GET /api/mappings/{id}` | → the mapping file as JSON | S4 / REQ-18 |
| `PUT /api/mappings/{id}` | mapping file JSON → `204`, or `422 { reasons }` | S4 / REQ-19, REQ-20 |

HTTP status rule (AD-10): `POST /api/convert` returns `200` for both outcomes. A missing or empty `xml` returns `400`.

**Default target (AD-2).** WHEN `targetVersion` is omitted, the converter converts to the one supported version that is not the source version.

## Data schema and migrations

No database. The persistent data is the mapping configuration: UTF-8 JSON files in `mappings/`, committed to git. Git history is the rollback.

```
schemas/{version}/error.xsd          dummy Error transaction schema, one per version (AD-14)
mappings/
  envelope.json                       SCRIPT-wide names and error codes, shared by every transaction (AD-6)
  error-template.xml                  NCPDP Error body for Can not convert (AD-14)
  2017071-to-2023011/
    segments/patient.json
    segments/prescriber.json
    segments/pharmacy.json
    transactions/newrx.json           file name = transaction name, lower case
  2023011-to-2017071/
    segments/patient.json
    segments/prescriber.json
    segments/pharmacy.json
    transactions/newrx.json
```

**`envelope.json`**

```json
{
  "supportedVersions": ["2017071", "2023011"],
  "versionAttributes": ["DatatypesVersion", "TransportVersion", "TransactionVersion", "StructuresVersion", "ECLVersion"],
  "bodyElement": "Body",
  "headerElement": "Header",
  "swapOnReply": ["To", "From"],
  "errorCode": "900",
  "errorCodes": {
    "MalformedXml":        "3000",
    "UnsupportedVersion":  "3000",
    "InconsistentVersion": "3000",
    "InputSchemaInvalid":  "3000",
    "NoMapping":           "3000",
    "ConfigInvalid":       "3000",
    "OutputSchemaInvalid": "3000"
  }
}
```

Every reason uses DescriptionCode `3000` for now (user, 2026-12-20). A code per reason is a change to this table only.

**`error-template.xml`** — the Error body. The engine fills the three placeholders as text, XML-escaped.

```xml
<Body>
  <Error>
    <ErrorCode>{errorCode}</ErrorCode>
    <DescriptionCode>{descriptionCode}</DescriptionCode>
    <ErrorDescription>{errorDescription}</ErrorDescription>
  </Error>
</Body>
```

`error.xsd` types `ErrorDescription` as unbounded `xs:string`, so the joined text always fits. `{errorCode}` is always `900`, set in `envelope.json` as `"errorCode": "900"`. `{descriptionCode}` comes from `errorCodes` for the first reason. `{errorDescription}` joins every reason message with `"; "`.

**Segment file** — paths are relative to the element where a transaction mounts the segment.

```json
{
  "segment": "Patient",
  "rules": [
    { "op": "rename", "path": "HumanPatient/Gender", "to": "SexAtBirth" }
  ]
}
```

**Transaction file** — `at` and rule paths are relative to the transaction element (`Body/NewRx`).

```json
{
  "transaction": "NewRx",
  "mounts": [
    { "segment": "patient",    "at": "Patient" },
    { "segment": "pharmacy",   "at": "Pharmacy" },
    { "segment": "prescriber", "at": "Prescriber" }
  ],
  "rules": [
    { "op": "rename", "path": "MedicationPrescribed/DrugCoded/DEASchedule", "to": "ControlledSubstanceSchedule" }
  ]
}
```

**Rule paths (AD-5).** A `path` is an XPath location path made of child steps only, for example `HumanPatient/Gender`. The engine resolves each step in the message namespace, so rules need no namespace prefix.

**Rule vocabulary (AD-4).** Exactly two operations in this release. For each element the engine applies the matching `drop` or `rename` rule; with no rule, the element passes through unchanged (REQ-11).

The engine never compares the two schemas. It copies every node without a rule as is, then validates the whole output against the target XSD (user, 2026-12-20). A changed node with no rule (for example a new required child) fails that check, so the converter returns Can not convert (INV-1). A node whose type only widens (D5) needs no rule.

| `op` | Fields | Effect |
|---|---|---|
| `rename` | `path`, `to` | Changes the element's local name. Keeps namespace, position, attributes, children and value. |
| `drop` | `path`, optional `note` | Removes the element and its subtree. Adds one `ElementDropped` warning per removed element (INV-4). |

**How D1–D5 map onto this.**

| Rule | Where it lives | 2017071 → 2023011 | 2023011 → 2017071 |
|---|---|---|---|
| D1 version bump | engine + `envelope.json` (AD-6) | rewrite each `versionAttributes` value to the target version | same |
| D2 Gender | `segments/patient.json` | `rename HumanPatient/Gender → SexAtBirth` | `rename HumanPatient/SexAtBirth → Gender`; `drop HumanPatient/GenderIdentity` |
| D3 schedule | `transactions/newrx.json` | `rename …/DEASchedule → ControlledSubstanceSchedule` | reverse rename |
| D4 prescriber | `segments/prescriber.json` | `drop NonVeterinarian/Identification/NCPDPID`; `drop NonVeterinarian/BusinessName`; missing NPI or Name fails the target schema (REQ-13) | no rules |
| D5 note length | none | pass-through | pass-through; a note over 210 characters fails the target schema. The engine never truncates (INV-3). |

`segments/pharmacy.json` has an empty `rules` list in both directions. It is mounted now so that other transactions can reuse it (PRD composite mappings).

**Load-time checks (REQ-08).** The loader reads `envelope.json`, the transaction file and every mounted segment before mapping starts. Any of these is `ConfigInvalid` and stops the conversion:
- the JSON does not parse, has an unknown field, or misses a required field;
- `op` is not `rename` or `drop`;
- a mount names a segment file that does not exist;
- two rules resolve to the same absolute path (AD-5).

**Migrations.** None. A future change to the file format adds a `"formatVersion"` field at that time.

## Component and state flows

### Conversion pipeline (AD-2)

```mermaid
sequenceDiagram
  participant Caller as API or test
  participant Conv as MessageConverter
  participant Env as envelope.json
  participant Xsd as SchemaCache
  participant Map as MappingLoader
  Caller->>Conv: Convert(xml, targetVersion)
  Conv->>Conv: 1. parse (line info on)
  alt not well-formed
    Conv-->>Caller: CannotConvert MalformedXml
  end
  Conv->>Env: 2. read versionAttributes, supportedVersions
  alt missing, unequal or unsupported
    Conv-->>Caller: CannotConvert InconsistentVersion / UnsupportedVersion
  end
  Conv->>Xsd: 3. validate input against schemas/{source}/{transaction}.xsd
  alt errors
    Conv-->>Caller: CannotConvert InputSchemaInvalid (all errors)
  end
  alt 4. target == source
    Conv-->>Caller: Converted, Xml = original input string
  end
  Conv->>Map: 5. get mapping set from cache, or load envelope + transaction + mounted segments
  alt file missing / invalid
    Conv-->>Caller: CannotConvert NoMapping / ConfigInvalid
  end
  Conv->>Conv: 6. resolve rules on input tree, apply, rewrite version attributes
  Conv->>Xsd: 7. serialize, validate against schemas/{target}/{transaction}.xsd
  alt errors
    Conv-->>Caller: CannotConvert OutputSchemaInvalid (all errors)
  else valid
    Conv-->>Caller: Converted, Xml + Warnings
  end
```

The same-version step (4) runs after the input check, so that INV-1 still holds when target equals source.

### Mapping editor save (AD-11)

```mermaid
sequenceDiagram
  participant UI as Mapping editor
  participant Api as PUT /api/mappings/{id}
  participant Disk as mappings/
  UI->>Api: edited file JSON
  Api->>Api: id is in the GET /api/mappings list? else 404
  Api->>Api: strict deserialize + load-time checks with the edited file in place (in memory)
  alt invalid
    Api-->>UI: 422 reasons (file keeps last valid content)
  else valid
    Api->>Disk: write {file}.tmp, then File.Replace over {file}
    Api->>Api: remove affected sets from IMappingCache
    Api-->>UI: 204
  end
  Note over UI,Disk: save clears the cached set; next POST /api/convert reloads it (AD-9)
```

## Invariants and decisions

### AD-1 — One library, thin hosts
- **Binds:** S1–S4, REQ-01, REQ-15, OKR-2.
- **Prevents:** conversion logic that exists only in the API or the web app.
- **Rule:** `Ncpdp.Converter` holds all conversion logic and has no reference to Azure Functions or HTTP. The API and the tests call `IMessageConverter.Convert(string xml, string targetVersion)`. The web app holds no conversion logic.

### AD-2 — Fixed pipeline order
- **Binds:** S1, S3, INV-1, REQ-03 to REQ-08, REQ-13.
- **Prevents:** stories that report different errors for the same message.
- **Rule:** The converter runs parse, version check, input check, same-version check, mapping load, mapping, output check, in that order. The converter stops at the first step that fails. Schema steps report all errors of that step, not only the first.
- **Rule:** WHEN the caller gives no target version, the converter uses the one supported version that differs from the source version.

### AD-3 — JSON mapping files, strict C# records
- **Binds:** S1, S2, S4, REQ-08, REQ-19.
- **Prevents:** the engine and the editor disagreeing on what a valid file is.
- **Rule:** Mapping files are JSON under `mappings/`. `System.Text.Json` deserializes them into C# records with unknown members disallowed and required members enforced. The engine and the save endpoint call the same loader.
- **Why:** JSON is native to both TypeScript and .NET, and needs no extra package.

### AD-4 — Closed rule vocabulary
- **Binds:** S1, S2, S4, INV-2, INV-3.
- **Prevents:** scripting or value-producing rules that could invent data.
- **Rule:** A rule is `rename` or `drop`. A new operation needs a new AD in this document before a story adds it.
- **Why:** An `expression` operation is expected later. The `op` field makes that addition non-breaking; its AD must say how it keeps INV-3.

### AD-5 — Rules match the input tree, one rule per element
- **Binds:** S1, S2, S4, REQ-10.
- **Prevents:** results that depend on the order in which rules run.
- **Rule:** The engine resolves every rule path against the input message before it changes anything. Paths are XPath child-step location paths in the message namespace, with no wildcards, axes or predicates. IF two rules resolve to the same absolute path, THEN the loader returns `ConfigInvalid` naming both rules. A path that matches nothing in the message is not an error.

### AD-6 — No NCPDP names in engine code
- **Binds:** S1, INV-2, REQ-24, OKR-2.
- **Prevents:** NewRx or SCRIPT knowledge hiding in C#.
- **Rule:** Engine code contains no element or attribute name from any XSD in `schemas/`. SCRIPT-wide names live in `envelope.json`. A test collects every `name="…"` from `schemas/**/*.xsd`, including `error.xsd`, and fails if one appears as a string literal in `src/Ncpdp.Converter/**/*.cs`.

### AD-7 — All version attributes must agree
- **Binds:** S1, S3, REQ-02, REQ-04.
- **Prevents:** converting a message whose version is ambiguous.
- **Rule:** The source version is the common value of all `versionAttributes`. IF one is missing or the values differ, THEN the converter returns `InconsistentVersion` listing each attribute and value.

### AD-8 — Schemas found by convention, one set per version
- **Binds:** S1, S3, REQ-05, REQ-13, OKR-2 Good.
- **Prevents:** a schema set that mixes both versions under the shared namespace.
- **Rule:** The schema for a message is `schemas/{version}/{transaction lower case}.xsd`. The engine builds one `XmlSchemaSet` per file and caches it by path and last-write time. Validation reads the XML string through an `XmlReader` with `ValidationType.Schema`, so that each error has a line and column.

### AD-9 — Mapping sets cached, checked against file times
- **Binds:** S1, S4, REQ-08, REQ-21.
- **Prevents:** stale rules after a save, and conversions on half-loaded configuration.
- **Rule:** The converter caches each fully loaded and checked mapping set behind an `IMappingCache` interface. The cache key holds the direction, the transaction and the last-write time of every file in the set. The converter reads file times on each call and reloads the set when one differs. The save endpoint removes the affected sets from the cache. The cache never holds a set that failed load-time checks.
- **Why:** The in-memory cache is the first implementation; a Redis implementation can replace it later without engine changes (user, 2026-12-20).

### AD-10 — One result shape, `200` for both outcomes
- **Binds:** S1–S3, REQ-14, REQ-15, UJ-5.
- **Prevents:** clients that treat "Can not convert" as a transport failure.
- **Rule:** `POST /api/convert` returns `ConversionResult` with status `200` for `converted` and `cannotConvert`. The API returns `400` only when `xml` is missing or empty.

### AD-11 — Validated, atomic, whitelisted saves
- **Binds:** S4, REQ-19, REQ-20.
- **Prevents:** a half-written file, and writes outside `mappings/`.
- **Rule:** The save endpoint accepts only an `id` that `GET /api/mappings` lists. The endpoint runs the AD-3 loader with the edited file before it writes. The endpoint writes a temporary file and replaces the target with `File.Replace`. Last write wins; there is one local user.

### AD-12 — Fixture-driven tests check schema validity and Error bodies
- **Binds:** S1–S3, REQ-23, OKR-1.
- **Prevents:** stories that each invent their own test style.
- **Rule:** Each test case is a folder in `tests/fixtures/` with `input.xml` and `case.json` (`targetVersion`, expected `outcome`). One xUnit theory runs every folder and reports each by name.
- **Rule:** WHEN the expected outcome is `converted`, the test passes only if `Xml` is valid against the target version's schema.
- **Rule:** WHEN the expected outcome is `cannotConvert`, the test passes only if `Xml` holds `Body/Error` with `ErrorCode` 900 (user, 2026-12-20). For `MalformedXml` and unknown versions, the test checks `Reasons` instead, because `Xml` is null.

### AD-13 — Web reaches the API through the Vite proxy
- **Binds:** S1, S4.
- **Prevents:** CORS setup and hard-coded ports in React code.
- **Rule:** React code calls relative `/api/...` URLs. `vite.config.ts` proxies `/api` to `http://localhost:7071`. The API finds the repository root by walking up from its base directory to the first folder that holds `mappings/`; the `CONVERTER_ROOT` setting overrides this.

### AD-14 — Can not convert returns an NCPDP Error message
- **Binds:** S3, REQ-03 to REQ-08, REQ-13, REQ-14, UJ-5.
- **Prevents:** SCRIPT clients that must parse a JSON error format to learn why a message failed.
- **Rule:** WHEN the outcome is `cannotConvert` and the source version is known, the converter puts a SCRIPT Error message in `Xml`. The Error message uses the source version in every `versionAttributes` value. The Error message copies `headerElement` from the input and swaps the `swapOnReply` elements whole (text and attributes, so `Qualifier` moves too). The converter fills the body from `error-template.xml`. The converter validates the Error message against `schemas/{source version}/error.xsd`. IF the source version is unknown, or the Error message fails that schema, THEN `Xml` is null and only `Reasons` carry the cause.
- **Why:** EHR clients (UJ-5) already route SCRIPT Error messages. The JSON `Reasons` list stays for the test bench and for tests.

**OKR and invariant check.**

| Item | Held by |
|---|---|
| Valid or nothing (INV-1) | AD-2 output check last; same-version step after input check |
| Config only (INV-2) | AD-4, AD-6 |
| Never invent data (INV-3) | AD-4 (no value-producing ops); D5 never truncates; version values come from the target version. The Error message (AD-14) is a new reply, not the converted message. |
| No silent loss (INV-4) | `drop` always emits `ElementDropped` |
| OKR-1 Good | AD-12 fixture per sample, D1–D5 and failure path (validity and Error body, not exact XML equality) |
| OKR-2 Passable | AD-6 test |
| OKR-2 Good (not targeted) | AD-8 convention + AD-3 files: a second transaction needs only an XSD and a transaction file |

## Stack

Verified on 2026-12-19 against this machine and npm / Microsoft Learn.

| Name | Version | Note |
|---|---|---|
| .NET SDK | 10.0.405 (installed) | target `net10.0`, LTS to November 2028 |
| Azure Functions runtime | v4, isolated worker | in-process model ended November 10, 2026 |
| Microsoft.Azure.Functions.Worker | ≥ 2.50.0 | minimum for .NET 10 |
| Microsoft.Azure.Functions.Worker.Sdk | ≥ 2.0.5 | minimum for .NET 10 |
| Azure Functions Core Tools | 4.17.0 (installed) | `func start` |
| System.Xml / System.Xml.Linq / System.Text.Json | in .NET 10 | no third-party packages in `Ncpdp.Converter` |
| xUnit | version `dotnet new xunit` writes | pin at scaffold |
| Node.js | 25.2.1 (installed) | Vite needs ^20.19 or ≥ 22.12 |
| Vite | 8.4.4 | `npm create vite@latest`, React + TS template |
| React | 19.3.1 | |
| @vitejs/plugin-react | 6.3.1 | |
| TypeScript | the version `create-vite` writes into `package.json` | npm latest is 7.1.2 |
| Vitest | 5.1.2 | only if a web story adds tests |

HTTP-only Functions need no storage account locally; leave `AzureWebJobsStorage` empty and skip Azurite (agreed 2026-12-20; not yet tried on this machine). IF `func start` refuses to run, THEN install Azurite and set `UseDevelopmentStorage=true`.

## Spine impact and deferred

**Spine impact.** None: there is no parent `arch-spine`.

**Changes to the driving PRD** (for John, `bmad-agent-pm`, to fold in):
- REQ-14: a Can not convert result also carries an NCPDP Error message (AD-14).
- REQ-01: the target version is optional; the default is the other supported version (AD-2).
- OKR-1: tests check that output is valid against the target schema, or that an Error body is present. They do not compare output to the other sample exactly (AD-12). The samples still match by content.

**Deferred to `bmad-build` (per story, against the code):**
- class and file names inside each project;
- XML output formatting (indentation, XML declaration), within AD-12's comparison rule;
- exact wording of each reason and warning message;
- how the mapping editor presents rules (form or JSON text) — screen design is Sally's (`bmad-agent-ux-designer`);
- the CI workflow file (`dotnet test` plus `npm run build` on each push).

**Deferred beyond this epic:** a Redis `IMappingCache` (AD-9); creating new mapping files from the editor (the editor edits only files that `GET /api/mappings` lists; a new transaction is added on disk); an `expression` rule operation (user, 2026-12-20); a test that checks every element differing between two schemas has a rule; transaction-specific overrides of a segment rule (AD-5 forbids overlap today); a `formatVersion` field for mapping files; generated TypeScript types from `contract.yaml`.

## Open questions

- **OQ-1 — Real schemas** (from the PRD): when can licensed NCPDP schemas replace the dummies? Owner: Ajit. Blocks: none in this release.
- **OQ-3 — D1 says "six" version attributes:** the schemas have five, plus `TransactionDomain`. Fix the wording in `docs/schema-differences.md`. Owner: Ajit. Blocks: none.
