---
title: 'Convert a NewRx forward, end to end'
type: feature
ticket: '1'
created: '2026-12-20'
status: built
baseline_revision: '4522c2583d7d567c338ccef808e7efa28f2dec48'
route: full
route_source: auto
risk: high
review: quick
review_source: pinned
lenses_ran: [quick]
review_loop_iteration: 0
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd", "samples/2017071/newrx-sample.xml", "samples/2023011/newrx-sample.xml"]
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Traces:** REQ-01, REQ-02, REQ-09, REQ-10, REQ-11, REQ-13, REQ-14, REQ-15, REQ-16, REQ-17, REQ-22, REQ-24, REQ-26; INV-1, INV-2, INV-3; OKR-1, OKR-2

**Problem:** The repository has schemas, samples and a design but no code: nobody can convert a 2017071 NewRx to 2023011.

**Approach:** Scaffold the solution (library, isolated-worker Functions API, xUnit tests, Vite React web app). Build a generic engine that reads `envelope.json` and composite mapping files (`rename` only), passes every other node through, rewrites version attributes, and validates output against the target XSD. Expose it over `/api` and drive it from a one-page test bench.

## Boundaries & Constraints

**Always:** INV-1 (return `converted` only when output passes the target XSD), INV-2 (no XSD element/attribute name as a string literal in `src/Ncpdp.Converter`; SCRIPT-wide names come from `envelope.json`), INV-3 (output values come only from input or mapping files). Use the result records, mapping layout and routes exactly as in the technical design and `contract.yaml`. `POST /api/convert` returns 200 for both outcomes, 400 for missing/empty `xml` (AD-10). Pipeline order per AD-2. `cannotConvert` carries `xml: null` until story 3.

**Decision (user, 2026-12-20):** Failures that story 3 owns (malformed XML, missing/unequal/unsupported version, missing or broken mapping file) get a minimal handling now: `cannotConvert` (detect: `reasons`) with the matching `ReasonCode` and a plain message, `xml` null, no dedicated fixtures. Story 3 adds the input-schema check, the Error message, final wording and fixtures.

**Never:** change `schemas/`, `samples/`, `docs/`. No `drop` op, reverse mappings or D4 drops (story 2). No input-schema check, same-version path, NCPDP Error message, `error.xsd`, `error-template.xml` or failure-path fixtures (story 3). No `/api/mappings` or editor (story 4). No third-party packages in the library.

## I/O & Edge-Case Matrix

| ID | Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----|----------|--------------|---------------------------|----------------|
| REQ-09, REQ-10, REQ-11, REQ-23 | Forward sample | `samples/2017071/newrx-sample.xml`, target `2023011` | `converted`; output valid against 2023011 XSD; has `SexAtBirth`, `ControlledSubstanceSchedule`; all five version attributes `2023011`; no warnings, no reasons | — |
| REQ-01 | Default target | same sample, no target | `targetVersion` `2023011`, `converted` | — |
| REQ-02, REQ-17 | Detect | same sample | `sourceVersion` `2017071`, `transaction` `NewRx`, empty reasons | — |
| REQ-13, INV-1 | Missing prescriber NPI | sample without prescriber `NPI`, target `2023011` | `cannotConvert`; ≥1 `OutputSchemaInvalid` with line/column; `xml` null; warnings empty | — |
| REQ-15 | Empty body | `{}` or `xml: ""` | HTTP 400 | — |
| REQ-24 | Planted literal | a `"NewRx"` literal added to a library file | config-only test fails naming the literal | done once by hand, then reverted |

</frozen-after-approval>

## Code Map

Greenfield: no application code exists. Layout fixed by the technical design ("Codebase grounding"):

- `NcpdpSchemaConvertor.sln` -- new; holds the three .NET projects.
- `src/Ncpdp.Converter/` -- new class library, `net10.0`, no package refs.
- `src/Ncpdp.Converter.Api/` -- new Functions v4 isolated worker; Worker ≥2.50.0, Worker.Sdk ≥2.0.5; `local.settings.json` gitignored, so commit `local.settings.example.json`.
- `tests/Ncpdp.Converter.Tests/` -- new xUnit project; `tests/fixtures/` holds case folders.
- `mappings/` -- new config tree (envelope + `2017071-to-2023011/` only).
- `web/` -- new Vite React TS app; `.gitignore` already covers `node_modules/`, `dist/`, `bin/`, `obj/`.
- `schemas/{version}/newrx.xsd` -- read-only. Same target namespace in both, so one `XmlSchemaSet` per file (AD-8).

## Tasks & Acceptance

**Execution:**
- [x] `NcpdpSchemaConvertor.sln`, three project files -- scaffold with `dotnet new` / `func init`; tests reference the library, the API references the library -- AD-1.
- [x] `mappings/envelope.json`, `mappings/2017071-to-2023011/segments/{patient,prescriber,pharmacy}.json`, `.../transactions/newrx.json` -- content exactly as the design's Data schema section; prescriber and pharmacy `rules: []` in this story -- REQ-10, D2, D3.
- [x] `src/Ncpdp.Converter/Results.cs` -- `ConversionResult`, `Outcome`, `Warning`, `Reason`, `ReasonCode`, `DetectResult` records as in seam contract 1.
- [x] `src/Ncpdp.Converter/Mapping/*` -- strict records (unknown members disallowed, required enforced), `MappingLoader`, `IMappingCache` + in-memory implementation keyed by direction, transaction and file write times -- AD-3, AD-9.
- [x] `src/Ncpdp.Converter/SchemaCache.cs` -- `schemas/{version}/{transaction lower}.xsd`, cached by path + write time; validate a string via `XmlReader` with line/column per error -- AD-8.
- [x] `src/Ncpdp.Converter/MessageConverter.cs` (+ `IMessageConverter`) -- `Convert(string xml, string? targetVersion = null)` and `Detect(string xml)`; pipeline parse → version → mapping load → resolve rules on input tree → apply → rewrite version attributes → serialize → output check -- AD-2, AD-5, AD-7.
- [x] `src/Ncpdp.Converter.Api/*Functions.cs`, `Program.cs` -- `POST convert`, `POST detect`, `GET versions`, `GET samples`, `GET samples/{*id}`; root by walking up to a folder with `mappings/`, `CONVERTER_ROOT` overrides; one log line per conversion -- REQ-15, REQ-17, REQ-22, AD-10, AD-13.
- [x] `tests/fixtures/forward-2017071-sample/`, `tests/fixtures/forward-missing-prescriber-npi/` -- `input.xml` + `case.json` -- REQ-23, REQ-13.
- [x] `tests/Ncpdp.Converter.Tests/FixtureTests.cs`, `ConverterTests.cs`, `ConfigOnlyTests.cs` -- fixture theory, default target, detect, D1–D3 assertions, config-only scan -- REQ-23, REQ-24.
- [x] `web/` -- Vite React TS; `vite.config.ts` proxies `/api` → `http://localhost:7071`; `src/api/types.ts` mirrors the contract; `App.tsx` test bench -- REQ-16, REQ-17, REQ-22, REQ-26, AD-13.
- [x] `README.md` -- run API, web and tests locally.

**Acceptance Criteria:**
- REQ-14: WHEN the outcome is `converted`, the result shall hold the XML and an empty reasons list; WHEN `cannotConvert`, the reasons and an empty warnings list.
- REQ-22: The API shall list all three files under `samples/` with version and file name, and return each one's XML by id; an unknown id returns 404.
- REQ-22: The test bench shall show each sample as a button that loads its XML into the input.
- REQ-17, REQ-26: WHEN the input changes, the test bench shall show "Source: 2017071" and "Transaction: NewRx" for the sample.
- REQ-16: WHEN the user selects Convert, the test bench shall show the converted XML and warnings, or the text "Can not convert" and each reason.
- REQ-24: `dotnet test` shall fail when any `name="…"` value from `schemas/**/*.xsd` appears as a C# string literal in `src/Ncpdp.Converter/**/*.cs`.

## Implementation Notes

- `GET /api/samples` and `GET /api/samples/{*id}` are one function (`Samples`): the Functions host matches the catch-all route for an empty id too, so a separate list function was shadowed (404).
- The loader accepts only `op: "rename"` in this story; `drop` (story 2) and any other op are `ConfigInvalid`. `note` on a rename is `ConfigInvalid`.
- Minimal story-3 handling: malformed XML → `MalformedXml`; missing/unequal version attributes → `InconsistentVersion`; unsupported source or target → `UnsupportedVersion`; no transaction file (including target == source, and 2023011 → 2017071 until story 2) → `NoMapping`; unreadable/invalid mapping or envelope → `ConfigInvalid` with `file`/`rule`. `xml` is null in every case. A body without exactly one child is reported as `NoMapping`.
- Output keeps the input's whitespace and comments (`LoadOptions.PreserveWhitespace`) and carries a UTF-8 XML declaration.
- `OutputSchemaInvalid` reasons carry line/column in the serialized output and the element path.
- API JSON uses `JsonSerializerDefaults.Web`, so `<`/`>` in `xml` are `\u003C`-escaped (valid JSON).
- `func init` left `src/Ncpdp.Converter.Api/.gitignore`; OpenTelemetry packages it added were removed.

## Plan Change Log

## Review Triage Log

**Pass 1 (quick lens):** high 0 · medium 2 · low 4 · false 1 · maybe-false 0. Routes: patch 6, rejected 1.

| # | Finding | Verdict | Route | Evidence / action |
|---|---------|---------|-------|-------------------|
| 1 | Null array items (`rules: [null]`, `mounts: [null]`, `versionAttributes: [null]`) or non-NCName envelope names throw outside `MappingException` → 500 | medium | patch | `MappingLoader.Resolve`/mount loop dereference items unchecked; `Convert`/`Detect` catch only `MappingException`. Contradicts AD-10 and the 2026-12-20 decision. Fix: loader rejects null items and invalid names as `ConfigInvalid`. |
| 2 | `sourceVersion` null when the version was read but is unsupported | low | patch | `MessageConverter.Detect` sets `version` only when supported; seam contract says null only when unreadable. Fix: return the read value. |
| 3 | `POST /api/detect` returns 400, not in `contract.yaml` | low | patch | `ConvertFunctions.Detect` returns `BadRequest()`; contract `/detect` lists 200 only and AD-10's 400 names `/convert`. Fix: missing/empty `xml` → 200 with `MalformedXml` reason. |
| 4 | Config-only scan desyncs on `'"'`, verbatim strings ending in `\`, multi-line strings; comment claims prefix handling | low | patch | `ConfigOnlyTests.StringLiteral` pairs quotes per line. Fix: flag any quote-delimited `"name"` occurrence in file text (simpler, superset). |
| 5 | Fixture's independent schema check ignores validation warnings (undeclared elements) | low | patch | `FixtureTests.SchemaErrors` lacks `ReportValidationWarnings`; `SchemaCache` sets it. One-line fix. |
| 6 | Test bench shows stale convert result/detection; detect error never cleared | medium | patch | `App.tsx` `convert()` has no request guard; detect effect never clears `detected`/`error`. Fix: ignore stale convert responses; clear stale detection and error. |
| 7 | Missing target XSD reported as `OutputSchemaInvalid`, not `ConfigInvalid` | false | reject | Outcome is still `cannotConvert` (INV-1 holds). Missing-schema handling is assigned to story 3 (user decision: `NoMapping` naming the missing file), outside this plan's minimal-failure decision, which names mapping files only. |

## Design Notes

- **JSON:** camelCase properties; `Outcome` serializes as `converted` / `cannotConvert`; `ReasonCode` serializes as its PascalCase name (`OutputSchemaInvalid`), matching the contract enum. Null fields stay in the payload.
- **Rename:** set `XElement.Name = el.Name.Namespace + to`; position, attributes and children stay (AD-4). Resolve every rule to elements first, then apply (AD-5). Absolute path = transaction element + mount `at` + rule `path`.
- **Transaction:** local name of the single child of `envelope.bodyElement`; mapping file `transactions/{name lower}.json`.
- **Fixture `case.json`:** `{ "targetVersion": "2023011", "outcome": "converted" }`; a `cannotConvert` case adds `"reasonCodes": ["OutputSchemaInvalid"]` (story 3 adds Error-body checks per AD-12).
- **Config-only scan:** regex `name="([^"]+)"` over every XSD; regex C# string literals (`"…"`, ignoring escapes) in library `.cs` files; exact match fails with file, line and name. Literals like `"rules"` are fine.

## Verification

**Commands:**
- `dotnet build NcpdpSchemaConvertor.sln` -- expected: no errors.
- `dotnet test` -- expected: all pass, fixtures listed by folder name, config-only test passes.
- `cd web && npm run build` -- expected: no type errors.
- `xmllint --noout --schema schemas/2023011/newrx.xsd <api output file>` -- expected: "validates".

**Manual checks (if no CLI):**
- `func start` + `npm run dev`: click the 2017071 sample → "Source: 2017071", "Transaction: NewRx"; Convert → XML with `SexAtBirth`; `curl -X POST localhost:7071/api/convert -d '{}'` → 400.
- Plant `"NewRx"` in a library file → `dotnet test` fails naming it; revert.

