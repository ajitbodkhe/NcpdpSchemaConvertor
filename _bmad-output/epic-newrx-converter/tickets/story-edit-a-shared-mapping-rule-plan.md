---
title: 'Edit a shared mapping rule'
type: feature
ticket: '4'
created: '2026-12-20'
status: draft
baseline_revision: ''
route: full
route_source: auto
risk: medium
review: ''
review_source: ''
lenses_ran: []
review_loop_iteration: 0
context: ["_bmad-output/epic-newrx-converter/tickets/story-edit-a-shared-mapping-rule.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml"]
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Traces:** REQ-18, REQ-19, REQ-20, REQ-21; INV-1, INV-2, INV-3

**Problem:** Mapping rules can only be changed by editing JSON on disk; the test bench has no way to view or safely edit them.

**Approach:** Add `/api/mappings` list, read and save per `contract.yaml` (plus the 422 `{ reasons, raw }` read response the story adds). Saving runs the same loader checks (AD-3) on every mapping set that includes the edited file, with the edit substituted in memory; a valid edit is written as two-space-indented JSON through a temp file and `File.Replace` (AD-11), and the cache entries it affects are removed (AD-9). The test bench gains a mapping editor. Plan approved under the user's goal of 2026-12-20 (build the remaining stories and merge each when green).

## Boundaries & Constraints

**Always:** INV-1, INV-2, INV-3. Only ids listed by `GET /api/mappings` are read or written (AD-11); unknown ids → 404 and no write. Refused edits leave the file's bytes unchanged. The engine and the save path share one loader. Conversion results and fixtures of stories 1–3 and 5 stay as they are.

**Never:** edit `envelope.json` or `error-template.xml` through the API; create or delete mapping files; add an `expression` op or a Redis cache. No change to `schemas/`, `samples/`, `docs/`.

## I/O & Edge-Case Matrix

| ID | Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----|----------|--------------|---------------------------|----------------|
| REQ-18 | List | `GET /api/mappings` | 8 entries: patient, prescriber, pharmacy, newrx per direction, with id, direction, kind, name | — |
| REQ-18 | Read | `GET /api/mappings/2017071-to-2023011/segments/patient` | file JSON with the `Gender → SexAtBirth` rename | — |
| REQ-18 | Broken file on disk | forward pharmacy file holds `{ "segment":`, then `GET` | 422; `ConfigInvalid` naming the file; `raw` equals the file text | — |
| AD-11 | Unknown id | `PUT` `..%2Fenvelope` and `nope` | 404; no file changes | — |
| REQ-19 | Bad op | `PUT` patient with `op` `copy` | 422 `ConfigInvalid` | file bytes unchanged |
| REQ-19 | Rename without `to` | `PUT` patient | 422 | file bytes unchanged |
| REQ-19, AD-5 | Overlap | `PUT` newrx with a rule on `Patient/HumanPatient/Gender` | 422 naming both rules | file bytes unchanged |
| REQ-20, REQ-21 | Valid save | `PUT` forward patient with `to` `Sex`, then convert the 2017071 sample | 204; file holds `Sex`, two-space indent; next convert `cannotConvert` naming `Sex` | — |
| REQ-21 | Disk edit | hand-edit forward patient file, then convert | next conversion follows the edit, no restart | — |

</frozen-after-approval>

## Code Map

- `src/Ncpdp.Converter/Mapping/MappingLoader.cs` -- `LoadSet` → private `Build(direction, transaction)` reads files via private `Read<T>(path)`; all load-time checks live in `Build`/`Resolve`/`LoadEnvelope`. Reuse them: do not duplicate checks.
- `src/Ncpdp.Converter/Mapping/MappingCache.cs` -- `IMappingCache.Remove(direction, transaction)` / `Clear()` already exist.
- `src/Ncpdp.Converter/Mapping/MappingFiles.cs` -- `SegmentFile`, `TransactionFile`, `MappingRule` records (strict via `MappingJson.Options`).
- `src/Ncpdp.Converter.Api/CatalogFunctions.cs` -- pattern for a catch-all `{*id}` route serving list and item in one function (the host matches the catch-all for an empty id; see story 1 notes). `ConvertFunctions.Json` helper.
- `src/Ncpdp.Converter.Api/Program.cs` -- DI: singletons for `RepositoryRoot`, `IMappingCache`, `MessageConverter`; the store must share the same `IMappingCache`.
- `web/src/App.tsx` (191 lines), `web/src/api/{client,types}.ts` -- single-page test bench; add the editor as a second view.
- `_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml` -- add the 422 response to `GET /mappings/{id}`.

## Tasks & Acceptance

**Execution:**
- [ ] `src/Ncpdp.Converter/Mapping/MappingLoader.cs` -- let `Build` (and so the checks) read selected files from an in-memory override `{ absolute path → text }`; add a public `Check(direction, transaction, overrides)` returning reasons -- AD-3, REQ-19.
- [ ] `src/Ncpdp.Converter/Mapping/MappingStore.cs` (new, in the library) -- `List()`, `Read(id)` (content, or 422 reasons + raw), `Save(id, json)`: id must be listed; checks every set that includes the file (segment → each transaction file of that direction that mounts it; transaction → itself); write `{file}.tmp` then `File.Replace`; two-space indent; remove affected cache entries -- REQ-18–21, AD-11.
- [ ] `src/Ncpdp.Converter.Api/MappingFunctions.cs` (new), `Program.cs` -- `GET mappings/{*id}` (list when empty, else read), `PUT mappings/{*id}`; 200/204/404/422 per contract -- REQ-18–20.
- [ ] `tests/Ncpdp.Converter.Tests/MappingStoreTests.cs` (new) -- one test per Matrix row on a `TestPaths.CopyRoot()` copy, with byte-equality checks for refused edits and a check that no file outside the target changed.
- [ ] `contract.yaml`, `web/src/api/types.ts`, `web/src/api/client.ts` -- 422 `{ reasons, raw }` on read; mappings types and calls.
- [ ] `web/src/MappingEditor.tsx` (new), `web/src/App.tsx` -- view switch (Test bench | Mappings); files grouped by direction; JSON text editor of the selected file showing rules (and mounts); Save; "Saved" on 204; reasons on 422 with the edit kept; a broken file opens with its reasons and raw text -- REQ-18–20.
- [ ] `README.md` -- how to edit rules in the editor.

**Acceptance Criteria:**
- REQ-20: The API shall write a saved file as JSON indented by two spaces.
- REQ-18: The editor shall list every file grouped by direction and show the selected file's rules (and mounts for a transaction file).
- REQ-19: WHEN a save returns 422, the editor shall show each reason and keep the user's edit on screen.
- REQ-18: WHEN a read returns 422, the editor shall show the reasons and the raw text for fixing.

## Implementation Notes

## Plan Change Log

## Review Triage Log

## Design Notes

- **Editor form:** a JSON textarea per file (the story leaves form or text to the builder). It reuses the server checks as the single source of truth; the client only checks that the text parses as JSON before sending.
- **Id:** `{direction}/{segments|transactions}/{name}`; the list is built by enumerating `mappings/*-to-*/{segments,transactions}/*.json`, and every read or write resolves the id against that list, never by path joining.
- **Overlap check on segment save:** a segment edit can collide with a transaction rule, so the check runs every transaction set in that direction that mounts the segment.

## Verification

**Commands:**
- `dotnet build NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: no errors or warnings.
- `dotnet test NcpdpSchemaConvertor.sln -nodeReuse:false` -- expected: all pass, including every MappingStoreTests case; existing tests unchanged.
- `cd web && npm run build` -- expected: success.
- `dotnet build-server shutdown` afterwards; leave no servers running. The machine is heavily loaded: never run two builds at once.

**Manual checks (if no CLI):**
- `func start` + `curl localhost:7071/api/mappings` → 8 entries; `curl -X PUT .../api/mappings/nope -d '{}'` → 404.
