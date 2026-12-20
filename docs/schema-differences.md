# Dummy schema differences: SCRIPT 2017071 → 2023011 (NewRx)

> **These schemas are dummies.** The official NCPDP SCRIPT XSDs are licensed to NCPDP
> members and are not included here. The files in `schemas/` copy the general shape of a
> NewRx message so we can build and test the converter. The differences below were
> chosen to exercise common kinds of conversion (version bump, rename, split, new
> required field, widened length). They are **not** a statement of the real 2023011 changes.
> Swap in the licensed schemas and update this table before any production use.

| ID | Kind | 2017071 | 2023011 | Conversion rule |
|----|------|---------|---------|-----------------|
| D1 | Version bump | `Message/@*Version = 2017071` | `= 2023011` | Rewrite all six version attributes. |
| D2 | Rename + new optional | `Patient/HumanPatient/Gender` (M/F/U) | `SexAtBirth` (M/F/U) + optional `GenderIdentity` | Copy `Gender` value to `SexAtBirth`; do not invent `GenderIdentity`. |
| D3 | Rename | `DrugCoded/DEASchedule` | `DrugCoded/ControlledSubstanceSchedule` | Rename element, keep child `Code`. |
| D4 | Optional → required | `Prescriber/NonVeterinarian/Identification/NPI` optional; `NCPDPID`, `BusinessName` allowed | `NPI` required; `NCPDPID`, `BusinessName` not allowed; `Name` required | Fail with a clear error if NPI or Name is missing; drop `NCPDPID` / `BusinessName` with a warning. |
| D5 | Widened length | `Note` max 210 | `Note` max 1000 | Copy as is (always fits). |

## Files

- `schemas/2017071/newrx.xsd`, `schemas/2023011/newrx.xsd`: dummy schemas
- `samples/2017071/newrx-sample.xml`, `samples/2023011/newrx-sample.xml`: the same fictitious prescription in each version (the 2023 file is the expected converter output)
- `samples/2023011/newrx-with-gender-identity.xml`: the 2023 prescription with `GenderIdentity`, to exercise the drop warning when converting back to 2017071

Validate with:

```bash
xmllint --noout --schema schemas/2017071/newrx.xsd samples/2017071/newrx-sample.xml
xmllint --noout --schema schemas/2023011/newrx.xsd samples/2023011/newrx-sample.xml
```
