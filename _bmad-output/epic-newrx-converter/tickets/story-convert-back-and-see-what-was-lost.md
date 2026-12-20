---
id: 2
type: story
title: "Convert back and see what was lost"
parent: "epic-newrx-converter"
covers: ["REQ-09", "REQ-12"]
okrs: ["OKR-1"]
invariants: ["INV-1", "INV-2", "INV-3", "INV-4"]
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "samples/2023011/newrx-sample.xml", "samples/2023011/newrx-with-gender-identity.xml"]
after: [1]
refined: true
hitl: false
risk: low
---

# Convert back and see what was lost

## Description

Priya converts a 2023011 NewRx to 2017071 and sees one warning for every element the conversion dropped. This story adds the `drop` rule, the reverse mapping set, and the D4 prescriber drops in the forward direction.

## Requirements

*Drop rule*
- **REQ-12 — Drop:** WHEN a `drop` rule matches an input element, the converter shall remove that element and its subtree from the output.
- **REQ-12 — Report drops:** WHEN a `drop` rule removes an element, the converter shall add one `ElementDropped` warning holding that element's absolute input path.
- **REQ-12 — No drop, no warning:** WHEN a `drop` rule matches nothing in the message, the converter shall add no warning.

*Reverse direction*
- **REQ-09 — Back direction:** WHEN the input is a valid 2023011 NewRx and the target is 2017071, the converter shall return outcome `converted`.
- **REQ-09 — Reverse rename (D2):** WHEN a 2023011 NewRx converts back, the converter shall rename `HumanPatient/SexAtBirth` to `Gender` through the reverse `segments/patient.json`.
- **REQ-09 — Drop GenderIdentity (D2):** WHEN a 2023011 NewRx with `GenderIdentity` converts back, the converter shall drop `HumanPatient/GenderIdentity` through the reverse `segments/patient.json`.
- **REQ-09 — Reverse rename (D3):** WHEN a 2023011 NewRx converts back, the converter shall rename `ControlledSubstanceSchedule` to `DEASchedule` through the reverse `transactions/newrx.json`.

*Forward D4 drops*
- **REQ-12 — Drop prescriber NCPDPID (D4):** WHEN a 2017071 NewRx with prescriber `Identification/NCPDPID` converts forward, the converter shall drop that element through `segments/prescriber.json`.
- **REQ-12 — Drop prescriber BusinessName (D4):** WHEN a 2017071 NewRx with prescriber `BusinessName` converts forward, the converter shall drop that element through `segments/prescriber.json`.

*Measurement*
- **REQ-23 (OKR-1) — Back fixtures:** The test suite shall hold a fixture for each 2023011 sample converting to 2017071, passing only on output valid against the 2017071 schema.

## Invariants & Boundaries

- Binding invariants: `INV-1` (valid or nothing), `INV-2` (config only), `INV-3` (never invent data), `INV-4` (no silent loss)
- Must not change: story 1's forward result for `samples/2017071/newrx-sample.xml` (still `converted`, still no warnings).
- Must not change: the pharmacy's `Identification/NCPDPID` and `BusinessName`; D4 drops apply to the prescriber only, in both versions.
- Must use exactly: the `drop` rule fields and `Warning` shape in the [technical design](../arch-epic-newrx-converter/arch-epic-newrx-converter.md#data-schema-and-migrations) and [contract.yaml](../arch-epic-newrx-converter/contract.yaml).
- Out of this story: failure paths and the Error message (story 3), including the D5 back case of a note over 210 characters; the mapping editor (story 4).

## Verification

| Case / ID | Input / Condition | Expected Observable Output | Check Method |
| --- | --- | --- | --- |
| REQ-09, REQ-12, INV-4 | `samples/2023011/newrx-with-gender-identity.xml`, target `2017071` | `converted`; output passes `schemas/2017071/newrx.xsd`; holds `Gender` and `DEASchedule`; exactly one warning, path `/Message/Body/NewRx/Patient/HumanPatient/GenderIdentity` | Fixture test |
| REQ-09 | `samples/2023011/newrx-sample.xml`, target `2017071` | `converted`; valid against the 2017071 schema; no warnings | Fixture test |
| REQ-12 (D4) | 2017071 sample plus prescriber `NCPDPID` and `BusinessName`, target `2023011` | `converted`; output passes `schemas/2023011/newrx.xsd`; prescriber holds neither element; pharmacy still holds both; exactly two warnings, paths `/Message/Body/NewRx/Prescriber/NonVeterinarian/Identification/NCPDPID` and `/Message/Body/NewRx/Prescriber/NonVeterinarian/BusinessName` | Fixture test |
| REQ-12 no match | `samples/2017071/newrx-sample.xml`, target `2023011` | No warnings (unchanged from story 1) | Fixture test |

Verify: In the test bench, load the 2023011 sample with GenderIdentity, pick target 2017071 and select Convert; the output shows `Gender` and one warning naming `GenderIdentity`.

## References

- parent — _bmad-output/epic-newrx-converter/epic-newrx-converter.md, section Requirements
- prd — _bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md, section UJ-2
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md (AD-4, AD-5, AD-12), section Data schema and migrations, "How D1–D5 map onto this"
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml
- domain — docs/schema-differences.md, rules D2–D4

## Notes

- Decision: 2026-12-20 — the D4 forward drops live here, not in story 1 (epic Notes).
- Decision: 2026-12-20 — the D4 fixture input is a copy of the 2017071 sample with `NCPDPID` and `BusinessName` added under the prescriber, kept in `tests/fixtures/`; `samples/` stays unchanged. The fixture puts `NCPDPID` before `NPI` and `BusinessName` before `Name`, so it is valid against `schemas/2017071/newrx.xsd`.
- Risk low: the drop warnings and the target schema check catch a wrong build, and nothing in this story changes the forward path story 1 proves.
