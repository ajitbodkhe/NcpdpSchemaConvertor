---
id: 4
type: story
title: "Edit a shared mapping rule"
parent: epic-newrx-converter
covers: [REQ-18, REQ-19, REQ-20, REQ-21]
okrs: []
invariants: [INV-1, INV-2, INV-3]
context: ["_bmad-output/epic-newrx-converter/epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md", "_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml", "samples/2017071/newrx-sample.xml"]
after: [1, 3]
refined: true
hitl: false
risk: medium
---

# Edit a shared mapping rule

## Description

Priya opens the mapping editor in the test bench, changes a shared segment rule and saves it to the repository; the next conversion follows the new rule with no rebuild or restart. An invalid edit is refused with the reason and the file stays as it was.

## Requirements

*HTTP API*
- **REQ-18 — List files:** WHEN a client requests `GET /api/mappings`, the API shall list every segment and transaction file for each direction, with id, direction, kind and name.
- **REQ-18 — Read a file:** WHEN a client requests `GET /api/mappings/{id}` with a listed id, the API shall return that file's JSON.
- **REQ-18 — Broken file on disk:** IF a listed file does not pass the load-time checks, THEN `GET /api/mappings/{id}` shall return status 422 with its `ConfigInvalid` reasons and the raw file text.
- **AD-11 — Unknown id:** IF the id is not in the `GET /api/mappings` list, THEN the API shall return status 404.
- **AD-11 — Nothing written for unknown id:** IF the id is not in the `GET /api/mappings` list, THEN the API shall write no file.
- **REQ-19 — Check before save:** WHEN a client sends `PUT /api/mappings/{id}`, the API shall run the load-time checks on every mapping set that includes the edited file.
- **REQ-19 — Refuse invalid:** IF the edited file fails a load-time check, THEN the API shall return status 422 with the `ConfigInvalid` reasons.
- **REQ-19 — File unchanged:** IF the API refuses an edit, THEN the file on disk shall keep its previous content.
- **REQ-20 — Save valid:** WHEN the edited file passes the checks, the API shall write it to its file under `mappings/` and return status 204.
- **REQ-20 — File format:** The API shall write a saved file as JSON indented by two spaces.
- **REQ-20 — Atomic write (AD-11):** The API shall write a temporary file and replace the target file with it.

*Converter*
- **REQ-21 — Live rules after save:** WHEN the API saves a mapping file, the converter shall use the saved rules on the next conversion.
- **REQ-21 — Live rules after a disk edit (AD-9):** WHEN a mapping file's last-write time changes, the converter shall reload that mapping set on the next conversion.

*Mapping editor*
- **REQ-18 — Pick a file:** The mapping editor shall offer every listed file, grouped by direction.
- **REQ-18 — Show rules:** WHEN the user selects a file, the mapping editor shall show its rules, and for a transaction file its mounts.
- **REQ-20 — Confirm save:** WHEN a save returns 204, the mapping editor shall show that the file was saved.
- **REQ-19 — Show refusal:** WHEN a save returns 422, the mapping editor shall show each reason.
- **REQ-18 — Open a broken file:** WHEN `GET /api/mappings/{id}` returns 422, the mapping editor shall show the reasons and the raw text for the user to fix.
- **REQ-19 — Keep the edit:** WHEN a save returns 422, the mapping editor shall keep the user's edit on screen.

## Invariants & Boundaries

- Binding invariants: `INV-1` (valid or nothing), `INV-2` (config only), `INV-3` (never invent data)
- Must not change: the conversion results and fixtures of stories 1–3.
- Must change: `contract.yaml` gains the 422 response `{ reasons, raw }` on `GET /mappings/{id}`; the TypeScript types follow.
- Must use exactly: the `/api/mappings` routes, `MappingFileInfo`, `SegmentFile`, `TransactionFile` and `Rule` in [contract.yaml](../arch-epic-newrx-converter/contract.yaml), and the same loader checks the converter uses (AD-3, story 3).
- Out of this story: editing `envelope.json` or `error-template.xml`; creating or deleting mapping files; an `expression` rule; a Redis cache (all deferred in the technical design).

## Verification

| Case / ID | Input / Condition | Expected Observable Output | Check Method |
| --- | --- | --- | --- |
| REQ-18 | `GET /api/mappings` | 8 entries: patient, prescriber, pharmacy and newrx for each direction | API test |
| REQ-18 | `GET /api/mappings/2017071-to-2023011/segments/patient` | the file's JSON, with the `Gender → SexAtBirth` rename | API test |
| REQ-18 broken file | Write `{ "segment":` into the forward pharmacy file by hand, then `GET` it | 422; `ConfigInvalid` naming the file; `raw` equals the file text | API test |
| AD-11 | `PUT /api/mappings/..%2Fenvelope` and `PUT /api/mappings/nope` | 404; no file under the repository changes | API test |
| REQ-19 | `PUT` patient with `op` `copy` | 422 with `ConfigInvalid`; file bytes unchanged | API test |
| REQ-19 | `PUT` patient with a rename that has no `to` | 422; file bytes unchanged | API test |
| REQ-19, AD-5 | `PUT` newrx transaction with a rule on `Patient/HumanPatient/Gender` (the patient segment's path) | 422 naming both rules; file bytes unchanged | API test |
| REQ-20, REQ-21 | `PUT` forward patient with `to` `Sex`, then convert the 2017071 sample | 204; file holds `Sex`, indented by two spaces; next convert is `cannotConvert` naming `Sex` | API test |
| REQ-21 | Edit the forward patient file on disk by hand, then convert | the next conversion follows the hand edit, with no restart | Integration test |
| REQ-18, REQ-19, REQ-20 | Browser: open the forward patient segment, enter `op` `copy`, save; then fix and save | reason shows and the edit stays on screen; then "saved" shows | Manual browser check |

Verify: With `func start` and `npm run dev` running, change the forward Patient rename from `SexAtBirth` to `Sex` in the mapping editor and save; `git diff` shows the change in `mappings/2017071-to-2023011/segments/patient.json`, and converting the 2017071 sample now returns "Can not convert" naming `Sex`. Set it back to `SexAtBirth`, save, and the sample converts again.

## References

- parent — _bmad-output/epic-newrx-converter/epic-newrx-converter.md, sections Requirements, Done when
- prd — _bmad-output/epic-newrx-converter/prd-epic-newrx-converter/prd-epic-newrx-converter.md, section UJ-4
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/arch-epic-newrx-converter.md (AD-3, AD-5, AD-9, AD-11, AD-13), sections Story seam contracts, Data schema and migrations, Mapping editor save
- architecture — _bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml, `/mappings`, `/mappings/{id}`

## Notes

- Decision: 2026-12-20 — no UX design (epic Notes); the builder picks the editor layout, form or JSON text. It needs a file picker grouped by direction, a rules view with edit, a Save button, and an area for "saved" or the refusal reasons.
- Decision: 2026-12-20 — saved files are JSON indented by two spaces, so `git diff` shows only the changed rule (user).
- Decision: 2026-12-20 — opening a file that fails the load-time checks returns 422 with the reasons and the raw text, so the user can fix it in the editor (user). This adds one response to `contract.yaml`.
- Risk medium: a bad save could stop every conversion that uses the file, but the check before save and the atomic write prevent it.
