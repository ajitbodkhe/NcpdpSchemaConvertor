---
title: 'Know why a message cannot convert'
type: feature
ticket: '3'
created: '2026-12-20'
status: built
baseline_revision: '5751179ff639d1194321c66296e2edd7924073d8'
route: full
route_source: auto
risk: medium
review: quick
review_source: pinned
lenses_ran: [quick]
review_loop_iteration: 0
context: ["_bmad-output/epic-newrx-converter/tickets/story-know-why-a-message-cannot-convert.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "docs/schema-differences.md", "schemas/2017071/newrx.xsd", "schemas/2023011/newrx.xsd"]
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Traces:** REQ-03, REQ-04, REQ-05, REQ-06, REQ-07, REQ-08, REQ-13, REQ-14, REQ-16, REQ-23; INV-1, INV-2, INV-3; OKR-1

**Problem:** Stories 1–2 handle failures minimally: no input-schema check, no same-version path, no NCPDP Error message (`xml` is null on every `cannotConvert`), a missing schema is reported as `OutputSchemaInvalid`, and the fixture suite has no case per failure path or per rule D4–D5.

**Approach:** Complete the AD-2 pipeline (input check, then same-version), add the AD-14 Error message built from `mappings/error-template.xml` and `envelope.json` and checked against new `schemas/{version}/error.xsd` files, and add one named fixture or unit test per reason code, per rule D1–D5 and per load-time check, as the story's Verification table lists. The test bench shows the Error message XML. Plan approved under the user's goal of 2026-12-20 (build the remaining stories and merge each when green).

## Boundaries & Constraints

**Always:** INV-1, INV-2 (Error element names come from `error-template.xml` and `envelope.json`; the config-only test also scans `error.xsd`), INV-3. Pipeline order and stop-at-first-failure per AD-2. Result shape, `ReasonCode` list and Error body exactly as in the technical design and `contract.yaml`. The `converted` results, warnings and fixtures of stories 1–2 stay as they are (the runner may assert more of them).

**Never:** change existing files in `schemas/`, `samples/`, `docs/` (only add the two `error.xsd`). No new reason code. No mapping editor or `/api/mappings` (story 4). No second transaction (story 5).

## I/O & Edge-Case Matrix

| ID | Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----|----------|--------------|---------------------------|----------------|
| REQ-03 | Unclosed tag | 2017071 sample with an unclosed tag | one `MalformedXml` with line and column | `xml` null |
| REQ-04 | Unsupported source | all version attributes `2016071` | one `UnsupportedVersion` naming `2016071` | `xml` null |
| REQ-04 | Unsupported target | 2017071 sample, target `2099` | one `UnsupportedVersion` naming `2099` | `xml` = Error in 2017071 |
| REQ-04, AD-7 | Inconsistent | `ECLVersion="2023011"` | one `InconsistentVersion` listing all five attributes | `xml` null |
| REQ-05 | Input invalid | no `MessageID`, target `2023011` | `InputSchemaInvalid` with line | `xml` = Error, `ErrorCode` 900 |
| REQ-06 | Same version | 2017071 sample, target `2017071` | `converted`; `xml` equals the input string; no warnings | — |
| REQ-06, INV-1 | Same version, invalid | no `MessageID`, target `2017071` | `InputSchemaInvalid` | `xml` = Error |
| REQ-07 | No mapping | valid 2017071 Error message, target `2023011` | one `NoMapping` naming `Error` and `2017071-to-2023011` | `xml` = Error |
| REQ-07 | No schema | `NewRx` renamed `RxRenewalRequest` | one `NoMapping` naming `RxRenewalRequest` and `schemas/2017071/rxrenewalrequest.xsd` | `xml` = Error |
| REQ-08 | Each load-time fault | bad JSON, unknown field, missing field, op `copy`, missing mounted segment, two rules on one path | `ConfigInvalid` naming the file (and rule where one applies); the restored good set loads next call | `xml` = Error |
| REQ-13 | No prescriber NPI | target `2023011` | `OutputSchemaInvalid`; `ErrorDescription` names the NPI error | `xml` = Error |
| D4 | No prescriber Name | target `2023011` | `OutputSchemaInvalid` | `xml` = Error |
| D5 | Note 210 forward | 210-char `Note`, target `2023011` | `converted`; `Note` unchanged | — |
| D5, INV-3 | Note 211 back | 2023011 sample, 211-char `Note`, target `2017071` | `OutputSchemaInvalid`; never truncated | `xml` = Error |
| AD-14 | Any Error message | known source, `cannotConvert` | Error version attributes = source; `To`/`From` swapped with `Qualifier`; passes `error.xsd` | Error fails its schema → `xml` null |

</frozen-after-approval>

## Code Map

- `src/Ncpdp.Converter/MessageConverter.cs` -- `Convert` pipeline; line ~79 placeholder for steps 3–4; `Fail(...)` (~line 305) always sets `xml` null; `Detect` already names unsupported/inconsistent versions.
- `src/Ncpdp.Converter/SchemaCache.cs` -- `SchemaPath(version, transaction)`, `Validate(xml, version, transaction, code)`; a missing file currently becomes a reason with the given code.
- `src/Ncpdp.Converter/Mapping/MappingLoader.cs` -- `LoadEnvelope`, `LoadSet` (caches only after `Build` succeeds: AD-9 already holds), duplicate-path check, `MappingException`.
- `mappings/envelope.json` -- already has `headerElement`, `swapOnReply`, `errorCode`, `errorCodes`; read them through `EnvelopeFile`.
- `tests/Ncpdp.Converter.Tests/FixtureTests.cs` -- `CaseSpec`, `cannotConvert` branch asserts `xml` null (line ~61); `SchemaErrors` hard-codes `newrx.xsd`.
- `tests/Ncpdp.Converter.Tests/ConverterTests.cs` -- minimal-failure tests (lines ~85–125, ~283) assert `xml` null; `Broken_mapping_file_returns_ConfigInvalid_naming_the_file` and `Broken_envelope_returns_ConfigInvalid` use `TestPaths.CopyRoot()`.
- `web/src/App.tsx` -- `describeReason` already shows line/column; the cannotConvert branch shows reasons only.

## Tasks & Acceptance

**Execution:**
- [x] `schemas/2017071/error.xsd`, `schemas/2023011/error.xsd` -- new dummy schemas: `Message` with the same six attributes (version fixed per file) and `Header` as the NewRx schema; `Body/Error` with `ErrorCode`, `DescriptionCode`, `ErrorDescription` (`xs:string`, unbounded) -- AD-14.
- [x] `mappings/error-template.xml` -- the Error body from the design, with the three placeholders -- AD-14.
- [x] `src/Ncpdp.Converter/SchemaCache.cs`, `MessageConverter.cs` -- step 3 validates input against the source schema (`InputSchemaInvalid`, all errors); a missing source or target schema file returns `NoMapping` naming the transaction and the file; step 4 returns `converted` with the original string -- AD-2, AD-8, REQ-05–07.
- [x] `src/Ncpdp.Converter/ErrorMessageBuilder.cs` (new) + `Fail` -- for a supported source version, build the Error message (root and attributes from the input with every version attribute set to source, header copied with `swapOnReply` elements swapped whole, body from the template in the message namespace, codes from `envelope.json`, description = reason messages joined by `"; "`), validate against `error.xsd`, else `xml` null -- AD-14, REQ-14.
- [x] `tests/fixtures/<case>/` -- one folder per Matrix row except REQ-08 (unit tests) and AD-14 (asserted by the runner on every Error); copies of samples with one change each.
- [x] `tests/Ncpdp.Converter.Tests/FixtureTests.cs` -- `case.json` gains `xml` (`"error"` | `"null"` | `"input"`) and `messageContains` (strings the reason messages must contain); `reasonCodes` must match exactly; for `"error"` assert `Body/Error/ErrorCode` 900, versions = source, swapped header, valid against `error.xsd` -- AD-12, REQ-23.
- [x] `tests/Ncpdp.Converter.Tests/ConverterTests.cs` -- update the story-1 minimal tests to the Error behaviour; one named test per REQ-08 fault including "next good set loads"; named `D1_…`–`D5_…` tests where no fixture carries the rule name -- REQ-08, REQ-23.
- [x] `web/src/App.tsx` -- when `cannotConvert` has `xml`, show it under "Error message" -- REQ-16.
- [x] `README.md` -- list the failure reasons and the Error message.

**Acceptance Criteria:**
- REQ-23: `dotnet test` shall list a named passing test for each sample, each rule D1–D5 and each of the seven reason codes.
- AD-2: The converter shall return only the reasons of the first failing step.
- REQ-16: WHEN a `cannotConvert` result holds `xml`, the test bench shall show the Error message XML beside the reasons.

## Implementation Notes

- `error.xsd` makes `MessageID` optional (`minOccurs="0"`); the rest of `Message` and `Header` match `newrx.xsd`. Without this the frozen Matrix rows REQ-05 and REQ-06/INV-1 (no `MessageID`, `xml` = Error) could not hold, because the header is copied into the Error.
- The Error transaction name is the single child of the template body, so `error.xsd` is found by AD-8 with no Error name in engine code. Placeholders are filled in one regex pass over text nodes, so a reason message holding `{errorCode}` is never expanded.
- Step 6 changes the document, so the converter snapshots the input root attributes and header before it; the Error built after step 7 uses the snapshot.
- `envelope.json` now also checks `headerElement` and `swapOnReply` entries as XML names (`ConfigInvalid`, no Error).
- Fixture runner: `reasonCodes` is compared as an exact ordered list; `xml` defaults to `"converted"` / `"error"` by outcome; `MalformedXml`/`InputSchemaInvalid`/`OutputSchemaInvalid` reasons must carry line and column; `messageContains` is checked in the reasons and in `ErrorDescription`. The story-1 `forward-missing-prescriber-npi/case.json` gained `xml` and `messageContains ["NPI"]` only.

## Plan Change Log

## Review Triage Log

**Pass 1 (quick lens):** high 0 · medium 0 · low 6 (4 patched, 2 rejected). Routes: patch 4, rejected 2.

| # | Finding | Verdict | Route | Evidence / action |
|---|---------|---------|-------|-------------------|
| 1 | Odd-length `swapOnReply` loads and the Error header goes out unswapped | low | patch | `ErrorMessageBuilder.Swap` pairs entries and drops an odd last one; loader checks names only. Fix: odd count → `ConfigInvalid`. |
| 2 | Unloadable source XSD reported as `InputSchemaInvalid` | low | patch | `SchemaCache.Validate` stamps load failures with the caller's code. Fix: load failure → `ConfigInvalid` naming the schema file. |
| 3 | AD-9 fault test runs with an empty cache | low | patch | `AssertConfigFault` writes the fault before any conversion. Fix: convert with good files first. |
| 4 | Error schema `MessageID` optional not logged as a plan change | low | reject | Names no defect in code: the deviation is needed by frozen rows REQ-05 and REQ-06/INV-1 and is recorded in Implementation Notes; surfaced to the user. |
| 5 | Template root not checked against `envelope.bodyElement` | low | reject | Only a hand-edited template mismatch reaches it, and the outcome is already safe (`xml` null, reasons intact); a check adds a new config rule. |
| 6 | `case.json` unknown keys ignored | low | patch | `JsonSerializerDefaults.Web` ignores unmapped members. Fix: `UnmappedMemberHandling.Disallow`. |

## Design Notes

- **Error document:** `new XElement(input root name, input root attributes)` with each `versionAttributes` value set to the source; header = deep copy of `envelope.headerElement`; for `swapOnReply` `[A, B]`, give the A element B's attributes and content and vice versa, keeping the element names. Template elements are re-homed into the root's namespace. Placeholders are replaced in text nodes only (`XText.Value`), so escaping is automatic.
- **DescriptionCode:** `errorCodes[first reason code]`; a missing entry → `xml` null (the reasons still say why).
- **No Error when:** source version unknown or unsupported, envelope unreadable (`ConfigInvalid` from `envelope.json`), template missing or invalid, or the Error fails `error.xsd`.
- **Missing schema → `NoMapping`:** check `File.Exists(SchemaPath)` before validating, at both steps 3 and 7.

## Verification

**Commands:**
- `dotnet build NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: no errors or warnings.
- `dotnet test NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: all pass; each Matrix row has a named fixture or test.
- `cd web && npm run build` -- expected: success.
- `xmllint --noout --schema schemas/2017071/error.xsd <Error xml from the no-NPI case>` -- expected: validates.
- Run `dotnet build-server shutdown` afterwards; leave no servers running.

**Manual checks (if no CLI):**
- `curl -X POST /api/convert` with the no-NPI message → 200, `cannotConvert`, `xml` holds the Error message.
