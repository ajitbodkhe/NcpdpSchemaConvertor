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

| Route | Purpose |
|---|---|
| `POST /api/convert` `{ "xml": "...", "targetVersion": "2023011" }` | Convert. `targetVersion` is optional (defaults to the other version). Returns `200` for both `converted` and `cannotConvert`; `400` when `xml` is missing or empty. |
| `POST /api/detect` `{ "xml": "..." }` | Source version and transaction. |
| `GET /api/versions` | Supported versions. |
| `GET /api/samples`, `GET /api/samples/{id}` | Sample messages from `samples/`. |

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
