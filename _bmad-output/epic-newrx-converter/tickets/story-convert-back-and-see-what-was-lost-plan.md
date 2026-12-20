---
title: 'Convert back and see what was lost'
type: feature
ticket: '2'
created: '2026-12-20'
status: built
baseline_revision: '3573fcfc7abc1fcab7b78b476b472660e790bb07'
route: oneshot
route_source: auto
risk: low
review: quick
review_source: pinned
lenses_ran: [quick]
review_loop_iteration: 0
context: ["_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "samples/2023011/newrx-sample.xml", "samples/2023011/newrx-with-gender-identity.xml"]
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Traces:** REQ-09, REQ-12, REQ-23; INV-1, INV-2, INV-3, INV-4; OKR-1

**Problem:** The converter only renames and only runs 2017071 → 2023011, so a 2023011 NewRx cannot convert back, and elements with no equivalent (GenderIdentity, prescriber NCPDPID/BusinessName) cannot be dropped with a warning.

**Approach:** Add the `drop` op (AD-4): remove the matched element and subtree and add one `ElementDropped` warning with its absolute input path; no match, no warning. Add the `2023011-to-2017071` mapping set (reverse D2 rename + GenderIdentity drop, reverse D3 rename, empty prescriber/pharmacy) and the forward D4 prescriber drops. Fixtures: both 2023011 samples back to 2017071 (one with exactly one GenderIdentity warning), and a D4 input (2017071 sample plus prescriber NCPDPID before NPI and BusinessName before Name) converting forward with exactly two warnings while the pharmacy keeps both. Story 1's forward sample stays `converted` with no warnings. Plans for this epic run under the user's goal (2026-12-20): build each remaining story and merge when green.

</frozen-after-approval>

## Implementation Notes

Oneshot: about 100 lines of engine and test code plus JSON and XML fixtures; the engine shape from story 1 already has the slot for a second op.

## Verification

**Commands:**
- `dotnet build NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: no errors or warnings.
- `dotnet test NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: all pass, including fixtures back-2023011-sample, back-2023011-gender-identity, forward-d4-prescriber-drops.
- `cd web && npm run build` -- expected: success.

## Review Triage Log

Pass 1 (quick lens): medium 0 · low 3 · false 3. Patched 3, rejected 3.

- low, patched — `FixtureTests`: warnings were checked only when `case.json` listed `warningPaths`; a missing list now means no warnings expected (INV-4 by default).
- low, patched — `ConverterTests` back-sample test: the MessageID blanking and its comment were wrong (both samples share the value); removed.
- low, patched — `README.md` described one direction and only `rename`; now covers both directions and `drop`.
- false — exact comparison with the other sample "contradicts AD-12": AD-12 says fixtures need not compare exactly; it does not forbid an extra unit test that does, and story 1 already does so.
- false — warning paths without a position index: the contract's `Warning.path` format has no index, and no schema element a drop rule can match repeats under one parent; changing it would change the contract.
- false — nested drops give one warning per element: AD-4 says one `ElementDropped` warning per removed element; that is the specified behaviour.
