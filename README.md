# NCPDP SCRIPT converter

Converts an NCPDP SCRIPT NewRx message between 2017071 and 2023011, in both directions. The engine is generic: every
element change comes from the JSON files in `mappings/`, and every output is checked against the
target schema in `schemas/` before it is returned. The schemas are dummies (see
`docs/schema-differences.md`).

| Folder | What it holds |
|---|---|
| `src/Ncpdp.Converter/` | Class library: pipeline, mapping loader, schema cache. No third-party packages. |
| `src/Ncpdp.Converter.Api/` | Azure Functions (isolated worker) HTTP API on `http://localhost:7071/api`. |
| `tests/Ncpdp.Converter.Tests/` | xUnit tests; `tests/fixtures/` holds one folder per test case. |
| `web/` | Vite + React + TypeScript test bench. |
| `mappings/` | Mapping configuration (`envelope.json`, one folder per direction). |

## Prerequisites

- .NET SDK 10
- Azure Functions Core Tools 4 (`func`)
- Node.js 20.19+ or 22.12+

## Run the tests

```bash
dotnet test
```

Each folder in `tests/fixtures/` runs as one case. `ConfigOnlyTests` fails if any element or
attribute name from `schemas/**/*.xsd` appears as a string literal in `src/Ncpdp.Converter`.

## Run the API

```bash
cp src/Ncpdp.Converter.Api/local.settings.example.json src/Ncpdp.Converter.Api/local.settings.json
cd src/Ncpdp.Converter.Api
func start
```

The API finds the repository root by walking up to the first folder that holds `mappings/`. Set
`CONVERTER_ROOT` in `local.settings.json` to point it somewhere else. No storage account is needed;
`AzureWebJobsStorage` stays empty (the host logs a storage health warning, which is harmless).

`MAX_REQUEST_BYTES` caps the request body for `POST /api/convert`, `POST /api/detect` and
`PUT /api/mappings/{id}` (default `1048576`, 1 MiB). A larger body gets `413 { error }` without being
read into memory. A value that is not a positive whole number stops the API at startup.

| Route | Purpose |
|---|---|
| `POST /api/convert` `{ "xml": "...", "targetVersion": "2023011" }` | Convert. `targetVersion` is optional (defaults to the other version). Returns `200` for both `converted` and `cannotConvert`; `400` when `xml` is missing or empty. |
| `POST /api/detect` `{ "xml": "..." }` | Source version and transaction. |
| `GET /api/versions` | Supported versions. |
| `GET /api/samples`, `GET /api/samples/{id}` | Sample messages from `samples/`. |
| `GET /api/mappings` | Every segment and transaction file, per direction: `{ id, direction, kind, name }`. |
| `GET /api/mappings/{id}` | One file's JSON, e.g. `2017071-to-2023011/segments/patient`. `422 { reasons, raw }` when the file on disk fails the load-time checks; `404` for an id not in the list. |
| `PUT /api/mappings/{id}` | Save one file: `204`, or `422 { reasons }` when the edit fails the checks (the file keeps its content); `404` for an id not in the list. |

```bash
python3 -c "import json;print(json.dumps({'xml':open('samples/2017071/newrx-sample.xml').read()}))" \
  | curl -s -X POST localhost:7071/api/convert -H 'Content-Type: application/json' --data @-
```

## Run the test bench

```bash
cd web
npm install
npm run dev
```

Open `http://localhost:5173`. The dev server forwards `/api` to `http://localhost:7071`, so start
the API first. Click a sample, check the detected source version and transaction, then Convert.

## Add a mapping rule

Mapping files live under `mappings/{source}-to-{target}/`:

- `transactions/{transaction lower case}.json` mounts shared segments and holds rules for that
  transaction. Paths are relative to the transaction element (for example `Body/NewRx`).
- `segments/{name}.json` holds rules relative to the element where a transaction mounts it.

A rule's `path` is a child-step path with no namespace prefix. There are two operations:

```json
{ "op": "rename", "path": "HumanPatient/Gender", "to": "SexAtBirth" }
{ "op": "drop", "path": "HumanPatient/GenderIdentity", "note": "2017071 has no gender identity element." }
```

`rename` changes the element's name and keeps everything else. `drop` removes the element and its
subtree and adds one `ElementDropped` warning with the element's path in the input; `note` is
optional and is added to the warning message.

Elements without a rule pass through unchanged. Two rules on the same element, unknown fields or a
missing mounted segment make the conversion fail with `ConfigInvalid`. Changed files are picked up
on the next conversion without a rebuild.

## Edit rules in the mapping editor

With the API and the test bench running, click **Mappings** at the top of the test bench. The left
column lists every segment and transaction file, grouped by direction. Click one to open its JSON;
below the text the editor shows its rules (and, for a transaction file, its mounts).

Edit the text and click **Save**. The API runs the same load-time checks as the converter on every
mapping set that includes the file, with your edit in place:

- If the edit passes, the API writes the file (JSON indented by two spaces, one rule per line)
  through a temporary file, and the editor shows **Saved**. The next conversion uses it; no restart
  is needed. `git diff mappings/` shows the change.
- If it fails, the editor lists each reason and keeps your edit on screen; the file on disk is not
  changed.

A file that already fails the checks on disk opens with its reasons above the raw text, so it can
be fixed and saved. Only the files the editor lists can be changed; `envelope.json` and
`error-template.xml` are edited on disk, and new mapping files are added on disk.

## When a message cannot convert

The converter runs these steps in order and stops at the first one that fails, returning only that
step's reasons (`outcome` `cannotConvert`):

| Step | Reason code | When |
|---|---|---|
| 1. Parse | `MalformedXml` | The input is not well-formed XML (line and column given). |
| 2. Version | `InconsistentVersion` | A version attribute is missing or the five values differ (each is listed). |
| 2. Version | `UnsupportedVersion` | The source or the target version is not in `supportedVersions`. |
| 3. Input check | `InputSchemaInvalid` | One per error against `schemas/{source}/{transaction}.xsd`. |
| 3. Input check | `NoMapping` | The source version has no schema file for the transaction. |
| 4. Same version | — | Target equals source: `converted`, `xml` is the input string unchanged. |
| 5. Mapping load | `NoMapping` | No `transactions/{transaction}.json` for the direction. |
| 5. Mapping load | `ConfigInvalid` | A mapping file fails a load-time check (names the file and rule). |
| 7. Output check | `OutputSchemaInvalid` | One per error against `schemas/{target}/{transaction}.xsd`. |

When the source version is known and supported, `xml` holds an NCPDP SCRIPT Error message in the
source version: the input header with `To` and `From` swapped (attributes included), and a body
filled from `mappings/error-template.xml`:

```xml
<Body>
  <Error>
    <ErrorCode>900</ErrorCode>
    <DescriptionCode>3000</DescriptionCode>
    <ErrorDescription>every reason message, joined with "; "</ErrorDescription>
  </Error>
</Body>
```

`ErrorCode` comes from `errorCode` in `mappings/envelope.json` and `DescriptionCode` from its
`errorCodes` table, keyed by the first reason code. The Error message is checked against
`schemas/{source}/error.xsd`. `xml` is null when the source version is unknown or unsupported,
when `envelope.json` or the template cannot be read, or when the Error message fails that schema;
the reasons still say why. The test bench shows the reasons and, below them, the Error message.
