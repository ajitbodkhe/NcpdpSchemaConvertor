---
id: 5
type: story
title: "Add a transaction with files only"
parent: epic-newrx-converter
covers: [REQ-25]
okrs: [OKR-2]
invariants: [INV-1, INV-2, INV-3]
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd"]
after: [1, 3]
refined: true
hitl: false
risk: low
---

# Add a transaction with files only

## Description

A test proves that a new SCRIPT transaction starts converting once its schemas and mapping files are added, with no code change, and that it reuses the shared segment rules. The transaction is a test-only dummy kept in test fixtures; NewRx stays the only shipped transaction.

## Requirements

*Second transaction*
- **REQ-25 (OKR-2) — Before the files:** WHEN the test-only transaction has no schema or mapping files, the converter shall return `NoMapping` naming that transaction.
- **REQ-25 (OKR-2) — Forward with files only:** WHEN its schemas and transaction files are added, the converter shall convert a valid 2017071 message of it to 2023011.
- **REQ-25 (OKR-2) — Back with files only:** WHEN its schemas and transaction files are added, the converter shall convert a valid 2023011 message of it to 2017071.
- **REQ-25 (OKR-2) — Shared segments:** WHEN its transaction file mounts the shared Patient segment, the converter shall apply that segment's rules to it.
- **REQ-25 (OKR-2) — Own rules:** WHEN its transaction file holds its own rule, the converter shall apply that rule to it.
- **REQ-25 (OKR-2) — No code change:** The second-transaction test shall add only files under `schemas/` and `mappings/` of a configuration copy.
- **REQ-02 — Detect it:** WHEN the converter reads a message of the test-only transaction, the converter shall report that transaction's name.
- **REQ-24 (OKR-2) — Names stay out of code:** The config-only test shall also fail when an element name from the test-only schemas appears in engine code.

## Invariants & Boundaries

- Binding invariants: `INV-1` (valid or nothing), `INV-2` (config only), `INV-3` (never invent data)
- Must not change: any NewRx result, warning or fixture from stories 1–3; the shipped files in `schemas/`, `samples/` and `mappings/`.
- Must use exactly: the schema path `schemas/{version}/{transaction lower case}.xsd` (AD-8), the mapping layout and the strict loader (AD-3) in the [technical design](../arch-epic-newrx-converter/arch-epic-newrx-converter.md#data-schema-and-migrations).
- Out of this story: shipping a second transaction; adding one through the web app (OKR-2 Excellent).

## Verification

| Case / ID | Input / Condition | Expected Observable Output | Check Method |
| --- | --- | --- | --- |
| REQ-25 before | Configuration copy without the test-only files; a 2017071 message of the test-only transaction | `cannotConvert`; one `NoMapping` naming the transaction | Integration test |
| REQ-25 forward | Same copy plus its two schemas and two transaction files; same message, target `2023011` | `converted`; output valid against the test-only 2023011 schema; `Gender` became `SexAtBirth` | Integration test |
| REQ-25 back | Same copy; a 2023011 message of it, target `2017071` | `converted`; output valid against the test-only 2017071 schema | Integration test |
| REQ-25 own rule | The transaction file holds one `rename` of its own | the renamed element appears in the output | Integration test |
| REQ-02 | Same messages | `transaction` holds the test-only transaction's name | Integration test |
| REQ-24 | A test-only element name planted as a string literal in engine code, by hand | the config-only test fails naming it | Test run, done once by hand |

Verify: Run `dotnet test` and see the named second-transaction test pass: `NoMapping` before the files are added, then `converted` both ways after, with the shared Patient rename applied.

## References

- parent — _bmad-output/epic-newrx-converter/epic-newrx-converter.md, sections OKRs, Requirements, Notes
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md (AD-3, AD-6, AD-8, AD-9, AD-13), sections Data schema and migrations, Invariants and decisions
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml

## Notes

- Decision: 2026-12-20 — the second transaction is a test-only dummy in `tests/fixtures/` (user). It mounts the shared Patient segment and holds a `Body` child with its own name; the builder picks the name and keeps its schemas small.
- Decision: 2026-12-20 — the test runs the converter on a temporary copy of the repository's `schemas/` and `mappings/`, then adds the test-only files to that copy.
- Decision: 2026-12-20 — the converter library takes its root folder as a setting, the same way the API uses `CONVERTER_ROOT` (AD-13); story 3's broken-configuration tests need the same setting.
- Risk low: nothing shipped changes; if the test fails, new transactions would need code, which the test makes visible.
