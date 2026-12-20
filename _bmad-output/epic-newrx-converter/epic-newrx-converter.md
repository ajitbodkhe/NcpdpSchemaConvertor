---
type: epic
title: "Developers convert NewRx messages between SCRIPT 2017071 and 2023011"
okrs: ["OKR-1", "OKR-2"]
invariants: ["INV-1", "INV-2", "INV-3", "INV-4"]
sources: ["_bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md", "docs/schema-differences.md"]
companions: ["_bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml"]
after: []
refined: true
risk: high
---

# NewRx Converter (SCRIPT 2017071 to 2023011)

## Description

A configuration-driven C# library converts a SCRIPT NewRx message between 2017071 and 2023011 in both directions, checks input and output against each version's schema, and reports every dropped element. A local Azure Functions API exposes it, and a local React + TypeScript test bench lets a developer convert messages and edit the mapping rules. Full journeys: [Epic PRD](prd-epic-newrx-converter/prd-epic-newrx-converter.md#journeys-and-flows); design: [Epic Technical Design](arch-epic-newrx-converter/arch-epic-newrx-converter.md).

## Outcome

An integration developer gets a schema-valid NewRx in the other SCRIPT version, or an actionable "Can not convert", from configuration alone (OKR-1 Good, OKR-2 Good).

## OKRs

| ID | Measure | Baseline | Passable | Good | Excellent | How Measured | Owning Stories |
| --- | --- | --- | --- | --- | --- | --- | --- |
| OKR-1 | Correct conversion | None (no code yet) | The 2017071 and 2023011 NewRx samples convert into each other exactly | Plus one test message per rule D1–D5 and per failure path passes | Licensed NCPDP schemas swapped in; all tests still pass | Automated test run (`dotnet test`, locally and in CI) | S1, S2, S3 |
| OKR-2 | Generic engine | None (no code yet) | NewRx converts with zero NewRx-specific code | A second transaction converts by adding only schemas and configuration | New transactions are added through the web app alone | Automated test run + code review | S1, S5 |

Target band: **Good** for OKR-1, **Good** for OKR-2.

## Invariants

- **INV-1 — Valid or nothing:** The converter shall return a converted message only when that message is valid against the target schema.
- **INV-2 — Config only:** The converter shall take every element mapping from the mapping configuration, with no transaction-specific rules in code.
- **INV-3 — Never invent data:** The converter shall not put a value in the output that neither the input nor the mapping configuration contains.
- **INV-4 — No silent loss:** IF the converter drops an input element, THEN the converter shall report that element as a warning.

## Requirements

*Conversion core*
- **REQ-01 — String in, string out:** The converter shall accept a message as an XML string and a target version, and return a conversion result.
- **REQ-02 — Detect source version:** The converter shall read the source version from the message's version attributes.
- **REQ-03 — Malformed input:** IF the input is not well-formed XML, THEN the converter shall return Can not convert with the parser error and line.
- **REQ-04 — Unsupported version:** IF the source version is not 2017071 or 2023011, THEN the converter shall return Can not convert with the version found.
- **REQ-05 — Input check:** IF the input is invalid against the source schema, THEN the converter shall return Can not convert with each schema error.
- **REQ-06 — Same version:** WHEN the target version equals the source version, the converter shall return the input unchanged.
- **REQ-07 — Missing mapping:** IF no mapping configuration exists for the transaction and direction, THEN the converter shall return Can not convert naming both.
- **REQ-08 — Broken configuration:** IF the mapping configuration cannot be loaded, THEN the converter shall return Can not convert naming the file and rule.
- **REQ-09 — Both directions:** The converter shall convert 2017071 to 2023011 and 2023011 to 2017071 for NewRx.
- **REQ-10 — Composite mapping:** The converter shall apply the shared segment mappings that a transaction mounts, then that transaction's own rules.
- **REQ-11 — Pass-through:** WHEN an input element has no mapping rule, the converter shall copy that element to the output unchanged.
- **REQ-12 — Report drops:** WHEN a mapping rule drops an element, the converter shall add a warning naming that element.
- **REQ-13 — Output check:** IF the output is invalid against the target schema, THEN the converter shall return Can not convert with each schema error.
- **REQ-14 — Result shape:** The conversion result shall contain either the converted XML and its warnings, or Can not convert and its reasons.

*HTTP API*
- **REQ-15 — API conversion:** WHEN a client sends a message and a target version to the API, the API shall return the conversion result.

*Test bench (web app)*
- **REQ-16 — Convert in browser:** WHEN the user selects Convert, the test bench shall show the converted XML and warnings, or Can not convert and reasons.
- **REQ-17 — Show source version:** WHEN the user pastes a message, the test bench shall show the detected source version.
- **REQ-26 — Show transaction:** WHEN the user pastes a message, the test bench shall show the detected transaction.
- **REQ-18 — View mappings:** The mapping editor shall show the rules of each shared segment and transaction for each direction.
- **REQ-19 — Safe save:** IF an edited mapping is invalid, THEN the mapping editor shall refuse the save and show the reason.
- **REQ-20 — Save to file:** WHEN the user saves a valid edit, the mapping editor shall write it to the configuration file in the repository.
- **REQ-21 — Live rules:** WHEN a configuration file changes, the converter shall use the changed rules on the next conversion without a rebuild.
- **REQ-22 — Sample messages:** The test bench shall offer the repository's sample messages for each version as one-click input.

*Measurement*
- **REQ-23 (OKR-1) — Conversion tests:** The test suite shall report pass or fail for each sample message, each rule D1–D5, and each failure path.
- **REQ-24 (OKR-2) — Config-only proof:** The test suite shall fail when the engine code contains a rule specific to one transaction.
- **REQ-25 (OKR-2) — Second transaction:** WHEN a transaction's schemas and mapping files are added, the converter shall convert that transaction with no code change.

## Story Coverage Matrix

| Story | Chunky Vertical Slice | Requirements Covered | Binding Invariants | OKRs Moved |
| --- | --- | --- | --- | --- |
| **S1** | Convert a NewRx forward, end to end: 2017071 sample in the test bench → valid 2023011 XML from the local API, engine driven by composite configuration only | REQ-01, REQ-02, REQ-09 (forward), REQ-10, REQ-11, REQ-13, REQ-14, REQ-15, REQ-16, REQ-17, REQ-22, REQ-24, REQ-26 | INV-1, INV-2, INV-3 | OKR-1, OKR-2 |
| **S2** | Convert back and see what was lost: 2023011 → 2017071 with a warning per dropped element | REQ-09 (back), REQ-12 | INV-1, INV-2, INV-3, INV-4 | OKR-1 |
| **S3** | Know why a message cannot convert: every failure path returns Can not convert with actionable reasons; the suite covers each rule and failure path | REQ-03, REQ-04, REQ-05, REQ-06, REQ-07, REQ-08, REQ-23 | INV-1, INV-2, INV-3 | OKR-1 |
| **S5** | Add a transaction with files only: a test-only transaction converts both ways once its schemas and mapping files are added, reusing the shared segments | REQ-25 | INV-1, INV-2, INV-3 | OKR-2 |
| **S4** | Edit a shared mapping rule: view and edit rules in the web app; valid edits save to the repository and apply on the next conversion | REQ-18, REQ-19, REQ-20, REQ-21 | INV-1, INV-2, INV-3 | — |

## Done when

- `dotnet test` reports a passing fixture for each sample message, each rule D1–D5, and each failure path, locally and in CI (OKR-1 Good, REQ-23).
- The config-only test passes on the engine and fails when a schema element name is planted as a string literal in `src/Ncpdp.Converter` (OKR-2 Passable, REQ-24, INV-2).
- A test adds a test-only transaction's schemas and mapping files to a copy of the configuration and converts it both ways, with no code change (OKR-2 Good, REQ-25).
- In the local test bench, the 2017071 sample converts to schema-valid 2023011 XML, and `samples/2023011/newrx-with-gender-identity.xml` converts back with exactly one `GenderIdentity` drop warning (UJ-1, UJ-2, INV-1, INV-4).
- A `POST /api/convert` sent with curl returns the same result shape the test bench shows, for one converted and one Can not convert message (UJ-5, REQ-14).
- A rule edited and saved in the mapping editor changes the file in `mappings/`, and the next conversion follows it with no rebuild (UJ-4).
- The README explains how to run the API and web app locally and how to add a mapping rule.

## Boundaries

- Non-goal: deployment to Azure; login; conversion history (PRD out of scope).
- Non-goal: SCRIPT versions other than 2017071 and 2023011.
- Non-goal: mapping configuration for transactions other than NewRx; the engine stays generic, only NewRx ships. S5's second transaction lives in test fixtures only.
- Non-goal: creating new mapping files from the editor, an `expression` rule operation, a Redis mapping cache, generated TypeScript types (arch-epic, deferred beyond this epic).
- Non-goal: licensed NCPDP schemas; this epic runs on the dummy schemas in `schemas/` (OQ-1).

## References

- prd — _bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md, sections Requirements, Chunky story slice map
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md, sections Story seam contracts, Invariants and decisions (AD-1 to AD-14)
- contract — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml
- domain — docs/schema-differences.md, rules D1–D5

## Notes

- Source conflict: arch-epic (2026-12-20, "Changes to the driving PRD") says a Can not convert result also carries an NCPDP Error message (AD-14); prd-epic REQ-14 names only reasons.
- Source conflict: arch-epic says the target version is optional and defaults to the other supported version (AD-2); prd-epic REQ-01 and REQ-15 take a target version.
- Source conflict: arch-epic says tests check schema validity or an Error body, not exact XML equality (AD-12); prd-epic OKR-1 Passable says the samples "convert into each other exactly".
- Decision: 2026-12-20 — the three source conflicts above are settled in the technical design's favor (user): a Can not convert result also carries an NCPDP Error message (AD-14); the target version is optional and defaults to the other supported version (AD-2); OKR-1 tests check schema validity or an Error body, not exact XML equality (AD-12). The Epic PRD is not edited.
- Decision: 2026-12-20 — no UX design for the test bench or mapping editor (user); screen layout is decided at build, per story.
- Open question: OQ-1 — when can licensed NCPDP SCRIPT 2017071 and 2023011 schemas replace the dummies? Owner: Ajit. Needed for OKR-1 Excellent; blocks nothing in this epic.
- Open question: OQ-3 — `docs/schema-differences.md` D1 says "six" version attributes; the schemas have five plus `TransactionDomain`. Owner: Ajit. Blocks nothing.
- Decision: 2026-12-20 — stories S1–S4 adopted verbatim from the prd-epic Chunky story slice map.
- Decision: 2026-12-20 — build order is one lane S1 → S2 → S3 → S4: all four change the engine or the mapping loader, so none run in parallel.
- Decision: 2026-12-20 — the `drop` operation and the D4 forward drops (`NCPDPID`, `BusinessName`) land in S2 with REQ-12, so S1 needs only `rename`; the 2017071 sample holds neither element.
- Decision: 2026-12-20 — OKR-2 target raised from Passable to Good (user): a new transaction converts once its schemas and mapping files are added, with no code change. The Epic PRD still says Passable and is not edited.
- Decision: 2026-12-20 — REQ-25 is proven with a test-only transaction in S5, built after S3; REQ-26 (show the transaction) joins S1 (user).
- Decision: 2026-12-20 — build order is S1 → S2 → S3 → S5 → S4, so the engine work finishes before the editor.
- Note: the technical design's OKR check lists OKR-2 Good as "not targeted". AD-3, AD-6 and AD-8 already carry it, so no design change is needed; the architect may update that table.
