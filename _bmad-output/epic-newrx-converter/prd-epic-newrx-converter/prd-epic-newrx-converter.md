---
title: "NewRx Converter (SCRIPT 2017071 to 2023011) — Epic PRD"
template: prd-epic
label: "Epic PRD"
version: 1.2.0
description: "One capability's requirements, with or without a parent PRD: journeys, EARS requirements, rules, measures."
not_for: "Work with several capabilities, which needs its outcomes and epic map first (`prd`); a hobby project, or an idea to try before committing (`prototype-plan`); a single story, which is a story ticket from Sofia (`bmad-agent-po`); a regulated or contracted baseline (`srs`)."
agents: [bmad-agent-pm]
facilitation_order: [context, invariants, journeys-and-flows, rules-edge-cases-and-failure-modes, requirements, instrumentation, seams, product-specifics, changes-to-the-parent, chunky-story-slice-map, open-questions]
guidance: .claude/skills/bmod-method/doc-templates/guidance-method.md
rubric: .claude/skills/bmod-method/doc-templates/rubric-planning.md
lint: uv run "{project-root}/_bmad/method/scripts/spec_lint.py" "{doc}"
status: final
sources: ["docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd", "samples/2017071/newrx-sample.xml", "samples/2023011/newrx-sample.xml"]
created: "2026-12-19"
updated: "2026-12-19"
view: offer
mode: freeform
---
# NewRx Converter (SCRIPT 2017071 to 2023011) — Epic PRD

## Table of Contents

- [Context](#context)
- [Invariants](#invariants)
- [Journeys and flows](#journeys-and-flows)
- [Requirements](#requirements)
- [Rules, edge cases and failure modes](#rules-edge-cases-and-failure-modes)
- [Instrumentation](#instrumentation)
- [Product specifics](#product-specifics)
- [Chunky story slice map](#chunky-story-slice-map)
- [Open questions](#open-questions)

## Context

**Problem.** Systems that exchange NCPDP SCRIPT messages run on different versions. A sender on 2017071 and a receiver on 2023011 cannot exchange messages without a translation step, and hand-written translation code is hard to change when the standard changes.

**What this is.** A reusable conversion library that takes a SCRIPT message as an XML string and returns the converted message as an XML string, in both directions (2017071 → 2023011 and 2023011 → 2017071).

**How it decides.** Element mapping is driven by configuration, one mapping set per direction, not by code. The converter validates its output against the target version's schema; if the output is not valid, it returns "Can not convert" with the reasons (each schema error) instead of a message.

**Information loss.** In either direction, an element with no equivalent in the target version is dropped, and every drop is reported as a warning next to the converted message.

**Input check.** The converter validates the incoming message against the source version's schema first; an invalid input returns "Can not convert" with the input's schema errors.

**How people reach it.** The library is the core. A local HTTP API (Azure Functions) exposes it, and a local web app (React + TypeScript) is the test bench: paste a message, pick a direction, see the result, warnings or reasons. The web app also lets the user view and edit the mapping configuration; saved edits are written to the configuration files in the repository.

**Scope.** The engine is generic for all SCRIPT transactions. The first release ships mapping configuration and schemas for NewRx only.

**Who uses it.** Developers integrating SCRIPT systems, who call the library or the HTTP API and use the web app to try messages and tune mappings.

**Out of scope.** Deployment to Azure; versions other than 2017071 and 2023011; login; conversion history.

**Key results.**

| | Passable | Good | Excellent | Measured by |
|---|---|---|---|---|
| **OKR-1 — Correct conversion** | The 2017071 and 2023011 NewRx samples convert into each other exactly | Plus one test message per rule D1–D5 and per failure path passes | Licensed NCPDP schemas swapped in; all tests still pass | Automated test run |
| **OKR-2 — Generic engine** | NewRx converts with zero NewRx-specific code | A second transaction converts by adding only schemas and configuration | New transactions are added through the web app alone | Automated test run + code review |

Target band for this epic: **Good** for OKR-1, **Passable** for OKR-2.

**Shared nouns.** *Message* (a SCRIPT XML document), *Transaction* (NewRx, RxRenewal, …), *Direction* (source version → target version), *Mapping configuration* (the rules for one transaction and direction), *Target schema* (the XSD of the target version).

## Invariants

- **INV-1 — Valid or nothing:** The converter shall return a converted message only when that message is valid against the target schema.
- **INV-2 — Config only:** The converter shall take every element mapping from the mapping configuration, with no transaction-specific rules in code.
- **INV-3 — Never invent data:** The converter shall not put a value in the output that neither the input nor the mapping configuration contains.
- **INV-4 — No silent loss:** IF the converter drops an input element, THEN the converter shall report that element as a warning.

## Journeys and flows

**Protagonist.** Priya, an integration developer who connects a 2017071 sender to a 2023011 receiver.

**Direction.** The converter detects the source version from the message's version attributes; the user picks only the target version.

**Composite mappings.** Mapping configuration is built from shared segment mappings (Patient, Prescriber, Pharmacy, …) that each transaction mounts, plus the transaction's own rules. A change to a shared segment mapping applies to every transaction that mounts it. The first release mounts the segments for NewRx only; other transactions reuse the segments later.

### UJ-1 — Priya gets a valid 2023 NewRx from a 2017 one
1. Priya picks the 2017071 sample or pastes her own NewRx into the test bench. (REQ-22, REQ-17, REQ-02)
2. The test bench shows "Source: 2017071"; Priya picks target 2023011 and selects Convert. (REQ-16)
3. The converter checks the input, applies the NewRx mapping (shared Patient, Prescriber, Pharmacy segments plus NewRx rules) and checks the output. (REQ-05, REQ-10, REQ-11, REQ-13)
4. **Value moment:** she gets valid 2023011 XML: version attributes read `2023011`, `Gender F` became `SexAtBirth F`, `DEASchedule` became `ControlledSubstanceSchedule`. (REQ-09, REQ-14)
5. She copies the result into her receiver's test feed.

### UJ-2 — Priya converts back and sees what was lost
1. Priya pastes a 2023011 NewRx that contains `GenderIdentity`, target 2017071.
2. **Value moment:** she gets valid 2017071 XML and one warning: "`GenderIdentity` dropped: no 2017071 equivalent". (REQ-09, REQ-12)

### UJ-3 — Priya learns why a message cannot convert
1. Priya pastes a 2017071 NewRx with no prescriber NPI. It is valid against the 2017071 schema. (REQ-05)
2. The output fails the 2023011 schema. (REQ-13)
3. **Value moment:** she gets no XML, only "Can not convert" and the reason: prescriber NPI is required in 2023011. (REQ-14, REQ-16)
4. Alternate: she pastes broken XML, an unsupported version, a transaction with no mapping, or a message invalid against its own schema; she gets "Can not convert" with the cause. Same version in and out returns the input unchanged. (REQ-03, REQ-04, REQ-05, REQ-06, REQ-07, REQ-08)

### UJ-4 — Priya fixes a mapping rule once for every transaction
1. Priya opens the mapping editor and selects the shared Patient segment, direction 2017071 → 2023011. (REQ-18)
2. She edits a rule and saves it; the change is written to the configuration file in the repository. An invalid edit is refused with the reason. (REQ-19, REQ-20)
3. **Value moment:** she converts the same message again and the output follows the new rule, with no code change and no rebuild. (REQ-10, REQ-21)

### UJ-5 — An EHR system converts through the API
1. A backend system sends a message and the target version to the local HTTP API. (REQ-15)
2. It receives the converted XML with any warnings, or "Can not convert" with reasons, in the same response shape the test bench uses. (REQ-14)

```mermaid
flowchart LR
  A[Message in] --> B{Valid against source schema?}
  B -- no --> X[Can not convert + input errors]
  B -- yes --> C[Apply mapping: shared segments + transaction rules]
  C --> D{Valid against target schema?}
  D -- no --> Y[Can not convert + output errors]
  D -- yes --> E[Converted XML + warnings for drops]
```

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
- **REQ-18 — View mappings:** The mapping editor shall show the rules of each shared segment and transaction for each direction.
- **REQ-19 — Safe save:** IF an edited mapping is invalid, THEN the mapping editor shall refuse the save and show the reason.
- **REQ-20 — Save to file:** WHEN the user saves a valid edit, the mapping editor shall write it to the configuration file in the repository.
- **REQ-21 — Live rules:** WHEN a configuration file changes, the converter shall use the changed rules on the next conversion without a rebuild.
- **REQ-22 — Sample messages:** The test bench shall offer the repository's sample messages for each version as one-click input.

*Measurement*
- **REQ-23 (OKR-1) — Conversion tests:** The test suite shall report pass or fail for each sample message, each rule D1–D5, and each failure path.
- **REQ-24 (OKR-2) — Config-only proof:** The test suite shall fail when the engine code contains a rule specific to one transaction.

## Rules, edge cases and failure modes

| Case | What the product does | REQ |
|---|---|---|
| Input is not well-formed XML | Can not convert, with the parser error and line | REQ-03 |
| Source version missing or not 2017071 / 2023011 | Can not convert: unsupported source version | REQ-04 |
| Input invalid against its source schema | Can not convert, with the input's schema errors | REQ-05 |
| Target version equals source version | Return the input unchanged | REQ-06 |
| No mapping configuration for the transaction and direction | Can not convert: no mapping for that transaction and direction | REQ-07 |
| Mapping configuration cannot be loaded | Can not convert, naming the file and rule; nothing converts on a partial configuration | REQ-08 |
| Input element has no mapping rule | Copy it to the output as is; the target schema check decides | REQ-11 |
| Mapped element has no equivalent in the target | Drop it and report a warning (INV-4) | REQ-12 |
| Output invalid against the target schema | Can not convert, with every schema error (INV-1) | REQ-13 |
| Editor save would make the configuration invalid | Refuse the save with the reason; the file keeps its last valid content | REQ-19 |
| Message size | No limit in this release | — |

## Instrumentation

| OKR | Signal | Where it is read | Who reads it |
|---|---|---|---|
| OKR-1 | Pass/fail per sample, rule and failure path (REQ-23) | Local `dotnet test` run and the CI run on each push | Developer, reviewer |
| OKR-2 | Config-only check (REQ-24) plus review of each engine change | Local test run, pull request review | Developer, reviewer |

## Product specifics

### Developers adopt it
- **Errors:** every Can not convert names its cause in words a developer can act on: the element, the line, and the schema rule (REQ-03 to REQ-08, REQ-13).
- **Samples:** the repository's sample messages load in one click (REQ-22) and double as test fixtures (REQ-23).
- **Onboarding:** A README explains how to run the API and web app locally, and how to add a mapping rule.

## Chunky story slice map

| Story | Outcome | Journeys |
|---|---|---|
| **S1 — Convert a NewRx forward, end to end** | Priya loads the 2017071 sample in the test bench and gets the matching 2023011 XML from the local API; the engine runs from composite configuration only. | UJ-1, UJ-5 |
| **S2 — Convert back and see what was lost** | Priya converts 2023011 → 2017071 and sees a warning for every dropped element. | UJ-2 |
| **S3 — Know why a message cannot convert** | Every failure path returns Can not convert with actionable reasons, and the test suite covers each rule and failure path. | UJ-3 |
| **S4 — Edit a shared mapping rule** | Priya views and edits mapping rules in the web app; valid edits save to the repository and apply on the next conversion. | UJ-4 |

**100% REQ Coverage Matrix**

| Item | Story | Item | Story |
|---|---|---|---|
| REQ-01 | S1 | REQ-14 | S1 |
| REQ-02 | S1 | REQ-15 | S1 |
| REQ-03 | S3 | REQ-16 | S1 |
| REQ-04 | S3 | REQ-17 | S1 |
| REQ-05 | S3 | REQ-18 | S4 |
| REQ-06 | S3 | REQ-19 | S4 |
| REQ-07 | S3 | REQ-20 | S4 |
| REQ-08 | S3 | REQ-21 | S4 |
| REQ-09 | S1 (forward), S2 (back) | REQ-22 | S1 |
| REQ-10 | S1 | REQ-23 (OKR-1) | S3 (S1 and S2 add their samples) |
| REQ-11 | S1 | REQ-24 (OKR-2) | S1 |
| REQ-12 | S2 | INV-1, INV-2, INV-3 | S1 (every story keeps them) |
| REQ-13 | S1 | INV-4 | S2 |

Uncovered items: none.

## Open questions

- **OQ-1 — Real schemas:** When can licensed NCPDP SCRIPT 2017071 and 2023011 schemas replace the dummies? Owner: Ajit. Needed for OKR-1 Excellent. Blocks: none in this release.
