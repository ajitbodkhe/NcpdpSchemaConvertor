---
id: 3
type: story
title: "Know why a message cannot convert"
parent: epic-newrx-converter
covers: [REQ-03, REQ-04, REQ-05, REQ-06, REQ-07, REQ-08, REQ-23]
okrs: [OKR-1]
invariants: [INV-1, INV-2, INV-3]
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd", "samples/2017071/newrx-sample.xml", "samples/2023011/newrx-sample.xml", "samples/2023011/newrx-with-gender-identity.xml"]
after: [1, 2]
refined: true
hitl: false
risk: medium
---

# Know why a message cannot convert

## Description

Priya gets "Can not convert" with an actionable reason, and an NCPDP Error message where the source version is known, for every failure path the pipeline has. This story also completes the fixture suite: one named test per sample, per rule D1–D5 and per failure path.

## Requirements

*Failure paths*
- **REQ-03 — Malformed input:** IF the input is not well-formed XML, THEN the converter shall return one `MalformedXml` reason holding the parser message, line and column.
- **REQ-04 — Unsupported version:** IF the common source version is not in `supportedVersions`, THEN the converter shall return one `UnsupportedVersion` reason naming the version found.
- **REQ-04 — Unsupported target:** IF the caller's target version is not in `supportedVersions`, THEN the converter shall return one `UnsupportedVersion` reason naming the target version.
- **REQ-04 — Inconsistent version (AD-7):** IF a version attribute is missing or the values differ, THEN the converter shall return one `InconsistentVersion` reason listing each attribute and its value.
- **REQ-05 — Input check:** IF the input is invalid against the source schema, THEN the converter shall return one `InputSchemaInvalid` reason per schema error, each with line and column.
- **REQ-07 — Missing mapping:** IF no transaction file exists for the transaction and direction, THEN the converter shall return one `NoMapping` reason naming the transaction and the direction.
- **REQ-07 — No schema:** IF the source version has no schema file for the transaction, THEN the converter shall return one `NoMapping` reason naming the transaction and file.
- **REQ-08 — Broken configuration:** IF a mapping file fails a load-time check, THEN the converter shall return a `ConfigInvalid` reason naming the file.
- **REQ-08 — Name the rule:** WHEN a `ConfigInvalid` reason comes from a rule, the reason shall name that rule.
- **REQ-08 — Each load-time check:** The loader shall return `ConfigInvalid` for each load-time check the technical design lists, including two rules resolving to the same absolute path.
- **REQ-08 — No half-loaded rules (AD-9):** WHEN a mapping set fails a load-time check, the converter shall keep that set out of the mapping cache.
- **AD-2 — Stop at first failing step:** The converter shall stop at the first failing pipeline step and return only that step's reasons.

*Same version*
- **REQ-06 — Same version:** WHEN the caller's target version equals the source version, the converter shall return outcome `converted` with the input string unchanged.
- **REQ-06 — Checked first (INV-1):** IF the target version equals the source version and the input is invalid against its schema, THEN the converter shall return `InputSchemaInvalid`.

*NCPDP Error message (AD-14)*
- **REQ-14 — Error message:** WHEN the outcome is `cannotConvert` and the source version is supported, the converter shall put a SCRIPT Error message in `xml`.
- **REQ-14 — Error versions:** The converter shall set every version attribute of the Error message to the source version.
- **REQ-14 — Error header:** The converter shall copy the input header into the Error message with `To` and `From` swapped, attributes included.
- **REQ-14 — Error body:** The converter shall fill the Error body from `mappings/error-template.xml`, with `ErrorCode` and `DescriptionCode` taken from `envelope.json`.
- **REQ-14 — Error description:** The converter shall set `ErrorDescription` to every reason message joined with `"; "`.
- **REQ-14 — Error check:** The converter shall validate the Error message against `schemas/{source version}/error.xsd`.
- **REQ-14 — No Error message:** IF the source version is unknown or unsupported, or the Error message fails its schema, THEN the converter shall return `xml` as null.

*Test bench*
- **REQ-16 — Show the cause:** WHEN the outcome is `cannotConvert`, the test bench shall show each reason with its line and column when present.
- **REQ-16 — Show the Error message:** WHEN a `cannotConvert` result holds `xml`, the test bench shall show that Error message XML.

*Measurement*
- **REQ-23 (OKR-1) — Named cases:** The test suite shall report a named pass or fail for each sample, each rule D1–D5, and each reason code.
- **REQ-23 (OKR-1) — Error fixtures (AD-12):** WHEN a fixture expects `cannotConvert` with a known source version, the test shall pass only if `xml` holds `Body/Error` with `ErrorCode` 900.
- **REQ-23 (OKR-1) — Null-xml fixtures:** WHEN a fixture expects `MalformedXml`, `UnsupportedVersion` or `InconsistentVersion`, the test shall pass only on the expected reason code.

## Invariants & Boundaries

- Binding invariants: `INV-1` (valid or nothing), `INV-2` (config only), `INV-3` (never invent data)
- Must not change: the `converted` results of stories 1 and 2, their warnings, and their fixtures.
- Must not change: the existing files in `schemas/`, `samples/` and `docs/`. This story adds `schemas/2017071/error.xsd` and `schemas/2023011/error.xsd`.
- Must use exactly: the `ReasonCode` list, the `ConversionResult` shape, `envelope.json` fields and the Error body in the [technical design](../arch-epic-newrx-converter/arch-epic-newrx-converter.md#story-seam-contracts) and [contract.yaml](../arch-epic-newrx-converter/contract.yaml).
- Must hold: `error.xsd` element names are covered by the config-only test (AD-6), so no Error element name appears in engine code.
- Out of this story: the mapping editor and its save checks (story 4).

## Verification

| Case / ID | Input / Condition | Expected Observable Output | Check Method |
| --- | --- | --- | --- |
| REQ-03 | 2017071 sample with an unclosed tag | `cannotConvert`; one `MalformedXml` with line and column; `xml` null | Fixture test |
| REQ-04 | 2017071 sample with all version attributes `2016071` | one `UnsupportedVersion` naming `2016071`; `xml` null | Fixture test |
| REQ-04 target | 2017071 sample, target `2099` | one `UnsupportedVersion` naming `2099`; `xml` holds `Body/Error` in 2017071 | Fixture test |
| REQ-04, AD-7 | 2017071 sample with `ECLVersion="2023011"` | one `InconsistentVersion` listing all five attributes; `xml` null | Fixture test |
| REQ-05 | 2017071 sample without `MessageID`, target `2023011` | `InputSchemaInvalid` with line; `xml` holds `Body/Error`, `ErrorCode` 900 | Fixture test |
| REQ-06 | 2017071 sample, target `2017071` | `converted`; `xml` equals the input string; no warnings | Fixture test |
| REQ-06, INV-1 | 2017071 sample without `MessageID`, target `2017071` | `InputSchemaInvalid`, not `converted` | Fixture test |
| REQ-07 | A valid 2017071 Error message (passes `schemas/2017071/error.xsd`), target `2023011` | one `NoMapping` naming `Error` and `2017071-to-2023011` | Fixture test |
| REQ-07 no schema | 2017071 sample with the `NewRx` element renamed `RxRenewalRequest`, target `2023011` | one `NoMapping` naming `RxRenewalRequest` and `schemas/2017071/rxrenewalrequest.xsd` | Fixture test |
| REQ-08 | Temporary mappings copy with each fault: bad JSON, unknown field, missing field, `op` `copy`, mount of a missing segment, two rules on one path | one named test per fault; `ConfigInvalid` naming the file (and rule where one applies); the next good set loads | Unit tests |
| REQ-13, UJ-3 | 2017071 sample without prescriber `NPI`, target `2023011` | `OutputSchemaInvalid`; `ErrorDescription` names the NPI error | Fixture test |
| D4 Name | 2017071 sample without prescriber `Name`, target `2023011` | `OutputSchemaInvalid` | Fixture test |
| D5 forward | 2017071 sample with a 210-character `Note`, target `2023011` | `converted`; `Note` unchanged | Fixture test |
| D5 back, INV-3 | 2023011 sample with a 211-character `Note`, target `2017071` | `OutputSchemaInvalid`; the note is never truncated | Fixture test |
| AD-14 | Any fixture with a known source version and `cannotConvert` | Error version attributes equal the source version; `To` and `From` swapped with `Qualifier`; passes `error.xsd` | Fixture test |
| UJ-5 | `curl -X POST /api/convert` with the no-NPI message | 200; `outcome` `cannotConvert`; `xml` holds the Error message | Manual curl |
| REQ-16 | Browser: paste a message with an unclosed tag, select Convert | "Can not convert" and the line number show | Manual browser check |

Verify: Run `dotnet test` and see a named passing test for each sample, D1–D5 and each reason code; then paste broken XML in the test bench and see "Can not convert" with the line number.

## References

- parent — _bmad-output/epic-newrx-converter/epic-newrx-converter.md, sections Requirements, Done when
- prd — _bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md, sections UJ-3, UJ-5
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md (AD-2, AD-6, AD-7, AD-8, AD-9, AD-12, AD-14), sections Story seam contracts, Data schema and migrations, Conversion pipeline
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml, `ConversionResult`, `Reason`
- domain — docs/schema-differences.md, rules D1–D5

## Notes

- Decision: 2026-12-20 — the NoMapping fixture converts an Error message: it has a schema (`error.xsd`) but no transaction file, so it reaches the mapping step without adding a test-only schema.
- Decision: 2026-12-20 — fault fixtures are copies of the samples with one change each, kept in `tests/fixtures/`; `samples/` stays unchanged.
- Decision: 2026-12-20 — a target version outside `supportedVersions` returns `UnsupportedVersion` naming the target version (user). The source version is known, so `xml` holds the Error message.
- Decision: 2026-12-20 — a transaction with no schema file returns `NoMapping` naming the transaction and the missing schema file (user). No new reason code.
- Risk medium: a wrong reason sends an integrator to fix the wrong thing, but INV-1 already stops invalid output reaching them.
