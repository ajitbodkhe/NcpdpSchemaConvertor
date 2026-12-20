---
title: 'Add a transaction with files only'
type: feature
ticket: '5'
created: '2026-12-20'
status: built
baseline_revision: '241230611fe6ceef5de757bb9e99dad97493cdcc'
route: oneshot
route_source: auto
risk: low
review: quick
review_source: pinned
lenses_ran: [quick]
review_loop_iteration: 0
context: ["_bmad-output/epic-newrx-converter/tickets/story-add-a-transaction-with-files-only.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md"]
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Traces:** REQ-25, REQ-02, REQ-24; INV-1, INV-2, INV-3; OKR-2

**Problem:** Nothing proves the engine converts a second transaction from files alone (OKR-2 Good).

**Approach:** Add a test-only dummy transaction `TestRx` (small 2017071 and 2023011 schemas, a transaction file per direction that mounts the shared `patient` segment and holds one own rename, and one message per version), kept under `tests/second-transaction/`. One test copies the repository's `schemas/` and `mappings/`, shows `NoMapping` naming `TestRx`, adds only those files to the copy, then converts both ways with the same converter instance: output valid against the test-only schemas, the shared Gender/SexAtBirth rename and the own rename applied, `transaction` reported as `TestRx`. The config-only test also scans the test-only schemas. No engine change. Plans for this epic run under the user's goal (2026-12-20): build the remaining stories and merge each when green.

</frozen-after-approval>

## Implementation Notes

Oneshot: test files and one test, no engine code.

Location: the story Notes place the dummy "in `tests/fixtures/`", but the fixture runner treats every folder there as a case and would fail on one without `input.xml`/`case.json`. The files live in `tests/second-transaction/` instead, so the runner stays strict; they remain test-only and unshipped, which is the decision's point.

## Verification

**Commands:**
- `dotnet build NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: no errors or warnings.
- `dotnet test NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: all pass, including `Second_transaction_converts_with_files_only`.
- Once by hand: plant `"RequestComment"` as a literal in a library file → the config-only test fails naming it; revert.

## Review Triage Log

Pass 1 (quick lens): no unmet requirements; low 2, both patched.

- low, patched — the "only schemas/ and mappings/" assertion could never fail (it checked paths it had built from those two folders). It now lists every file under `tests/second-transaction/` except `messages/` and fails on any other location.
- low, patched — the "before" step only exercised the missing-schema `NoMapping`. The test now adds the schemas first, asserts the loader's `NoMapping` naming `TestRx` and `2017071-to-2023011` on the same converter instance, then adds the mapping files.

The by-hand planted-literal check was not re-run: `Scan_catches_a_planted_literal` proves the scan, and the test now asserts `RequestComment` is in the scanned name set.
