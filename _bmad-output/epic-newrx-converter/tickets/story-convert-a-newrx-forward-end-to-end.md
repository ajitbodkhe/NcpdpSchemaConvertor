---
id: 1
type: story
title: "Convert a NewRx forward, end to end"
parent: "epic-newrx-converter"
covers: ["REQ-01", "REQ-02", "REQ-09", "REQ-10", "REQ-11", "REQ-13", "REQ-14", "REQ-15", "REQ-16", "REQ-17", "REQ-22", "REQ-24", "REQ-26"]
okrs: ["OKR-1", "OKR-2"]
invariants: ["INV-1", "INV-2", "INV-3"]
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd", "samples/2017071/newrx-sample.xml", "samples/2023011/newrx-sample.xml"]
after: []
refined: true
hitl: true
risk: high
---

# Convert a NewRx forward, end to end

## Description

Priya loads the 2017071 NewRx sample in the local test bench and gets schema-valid 2023011 XML back from the local API, with the engine driven only by the composite mapping configuration. This story also sets up the solution, the library, the Functions API, the Vite web app and the fixture test runner. A person runs `func start` and `npm run dev` on this machine and checks the result in the browser.

## Requirements

*Converter library*
- **REQ-01 — String in, string out:** The converter shall accept a message as an XML string and an optional target version, and return a conversion result.
- **REQ-01 — Default target:** WHEN the caller gives no target version, the converter shall convert to the supported version that differs from the source version.
- **REQ-02 — Detect source version:** The converter shall read the source version from the version attributes that `envelope.json` names.
- **REQ-02 — Detect transaction:** The converter shall read the transaction name from the local name of the single child of the body element.
- **REQ-09 — Forward direction:** WHEN the input is a valid 2017071 NewRx and the target is 2023011, the converter shall return outcome `converted`.
- **REQ-09 — Version rewrite (D1):** WHEN the converter converts a message, the converter shall set every version attribute in the output to the target version.
- **REQ-10 — Composite mapping:** The converter shall apply the rules of each segment the transaction file mounts, then the transaction file's own rules.
- **REQ-10 — Rename (D2):** WHEN the 2017071 sample converts forward, the converter shall rename `HumanPatient/Gender` to `SexAtBirth` through `segments/patient.json`.
- **REQ-10 — Rename (D3):** WHEN the 2017071 sample converts forward, the converter shall rename `DEASchedule` to `ControlledSubstanceSchedule` through `transactions/newrx.json`.
- **REQ-11 — Pass-through:** WHEN an input element has no mapping rule, the converter shall copy that element to the output with its value, attributes and children.
- **REQ-13 — Output check:** IF the output is invalid against the target schema, THEN the converter shall return outcome `cannotConvert` with one `OutputSchemaInvalid` reason per schema error.
- **REQ-14 — Converted shape:** WHEN the outcome is `converted`, the result shall hold the converted XML and an empty reasons list.
- **REQ-14 — Can not convert shape:** WHEN the outcome is `cannotConvert`, the result shall hold the reasons and an empty warnings list.

*HTTP API*
- **REQ-15 — API conversion:** WHEN a client posts `{ xml, targetVersion? }` to `POST /api/convert`, the API shall return the conversion result with status 200.
- **REQ-15 — Empty input:** IF the `xml` field is missing or empty, THEN the API shall return status 400.
- **REQ-17 — Detect endpoint:** WHEN a client posts `{ xml }` to `POST /api/detect`, the API shall return the source version and transaction.
- **REQ-22 — Sample list:** The API shall list every file under `samples/` through `GET /api/samples`, with its version.
- **REQ-22 — Sample content:** WHEN a client requests `GET /api/samples/{id}`, the API shall return that sample's XML.

*Test bench*
- **REQ-22 — One-click samples:** The test bench shall offer each listed sample as a one-click input.
- **REQ-17 — Show source version:** WHEN the user pastes or loads a message, the test bench shall show the detected source version.
- **REQ-26 — Show transaction:** WHEN the user pastes or loads a message, the test bench shall show the detected transaction.
- **REQ-16 — Show converted:** WHEN the user selects Convert and the outcome is `converted`, the test bench shall show the converted XML and its warnings.
- **REQ-16 — Show Can not convert:** WHEN the outcome is `cannotConvert`, the test bench shall show the text "Can not convert" and each reason.

*Measurement*
- **REQ-23 (OKR-1) — Fixture runner:** The test suite shall run every folder in `tests/fixtures/` as one named test case.
- **REQ-23 (OKR-1) — Forward fixture:** The test suite shall hold a fixture that converts the 2017071 sample and passes only when the output is valid against the 2023011 schema.
- **REQ-24 (OKR-2) — Config-only proof:** The test suite shall fail when any element or attribute name from `schemas/**/*.xsd` appears as a string literal in the converter library.

## Invariants & Boundaries

- Binding invariants: `INV-1` (valid or nothing), `INV-2` (config only), `INV-3` (never invent data)
- Must not change: the files in `schemas/`, `samples/` and `docs/`.
- Must use exactly: the conversion result, mapping file layout and HTTP routes in the [technical design](../arch-epic-newrx-converter/arch-epic-newrx-converter.md#story-seam-contracts) and [contract.yaml](../arch-epic-newrx-converter/contract.yaml).
- Out of this story: the `drop` operation, the reverse direction and D4 drops (story 2); malformed input, version and input-schema failures, the same-version case, missing or broken mappings, and the NCPDP Error message (story 3); the mapping editor and `/api/mappings` (story 4).

## Verification

| Case / ID | Input / Condition | Expected Observable Output | Check Method |
| --- | --- | --- | --- |
| REQ-09, REQ-10, REQ-11, REQ-23 | `samples/2017071/newrx-sample.xml`, target `2023011` | `converted`; output passes `schemas/2023011/newrx.xsd`; holds `SexAtBirth` and `ControlledSubstanceSchedule`; all version attributes `2023011`; no warnings | Fixture test |
| REQ-01 default target | Same sample, no target version | `targetVersion` is `2023011`, outcome `converted` | Unit test |
| REQ-02 | Same sample | `sourceVersion` `2017071`, `transaction` `NewRx` | Unit test, `POST /api/detect` |
| REQ-13, INV-1 | 2017071 sample with prescriber `NPI` removed, target `2023011` | `cannotConvert`; at least one `OutputSchemaInvalid` reason; no converted XML | Fixture test |
| REQ-15 | `curl -X POST /api/convert` with the sample | 200 with the result JSON | Manual curl |
| REQ-15 empty | `{}` | 400 | Unit or manual test |
| REQ-24 | Engine as built; then a temporary `"NewRx"` literal in a library file | Test passes; then fails naming the literal | Test run, done once by hand |
| REQ-16, REQ-17, REQ-22, REQ-26 | Browser: click the 2017071 sample, then Convert | "Source: 2017071" and "Transaction: NewRx" show; converted XML shows | Manual browser check |

Verify: With `func start` and `npm run dev` running, click the 2017071 sample in the test bench, select Convert, copy the output to a file, and `xmllint --noout --schema schemas/2023011/newrx.xsd <file>` reports it valid.

## References

- parent — _bmad-output/epic-newrx-converter/epic-newrx-converter.md, section Requirements
- prd — _bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md, sections UJ-1, UJ-5
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md (AD-1 to AD-10, AD-12, AD-13), sections Story seam contracts, Data schema and migrations, Stack
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml
- domain — docs/schema-differences.md, rules D1–D3

## Notes

- Decision: 2026-12-20 — no UX design (epic Notes); the builder picks the test bench layout. It needs a sample picker, an XML input box, a source version and transaction label, a Convert button, and an output area for XML, warnings and reasons.
- Decision: 2026-12-20 — a `cannotConvert` result carries no Error message XML until story 3 adds AD-14; until then `xml` is null.
- Assumption: `func start` runs with `AzureWebJobsStorage` empty (technical design, Stack). IF it refuses, THEN the person installs Azurite and sets `UseDevelopmentStorage=true`.
- High-risk extra check: run `xmllint` on the browser output (Verify line), not only the xUnit fixture, so the schema check is proven outside .NET.
