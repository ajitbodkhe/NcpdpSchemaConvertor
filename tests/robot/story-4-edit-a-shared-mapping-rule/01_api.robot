*** Settings ***
Documentation       HTTP API checks for /api/mappings. Expected results come from the story's
...                 requirements and Verification table, not from the current behaviour.
Resource            ../resources/mappings.resource
Test Teardown       Restore Mapping Files
Test Tags           api


*** Test Cases ***
List Shows Every Segment And Transaction File Per Direction
    [Documentation]    Verification: GET /api/mappings gives 8 entries: patient, prescriber,
    ...    pharmacy and newrx for each direction, each with id, direction, kind and name.
    [Tags]    REQ-18
    ${response}=    GET On Session    api    /mappings    expected_status=200
    ${files}=    Set Variable    ${response.json()}
    Length Should Be    ${files}    8
    FOR    ${file}    IN    @{files}
        Dictionary Should Contain Key    ${file}    id
        Dictionary Should Contain Key    ${file}    direction
        Dictionary Should Contain Key    ${file}    kind
        Dictionary Should Contain Key    ${file}    name
    END
    ${ids}=    Evaluate    sorted(f['id'] for f in $files)
    ${kinds}=    Create List    segments/patient    segments/prescriber    segments/pharmacy    transactions/newrx
    ${expected}=    Evaluate    sorted(f'{d}/{k}' for d, k in itertools.product(($FORWARD, $BACKWARD), $kinds))    modules=itertools
    Lists Should Be Equal    ${ids}    ${expected}

Read Returns The File JSON
    [Documentation]    Verification: GET the forward patient file gives its JSON, with the
    ...    Gender → SexAtBirth rename.
    [Tags]    REQ-18
    ${response}=    Get Mapping    ${PATIENT}
    ${on_disk}=    Read Mapping File    ${PATIENT}
    Json Files Should Be Equal    ${response.text}    ${on_disk}
    ${rule}=    Set Variable    ${response.json()}[rules][0]
    Should Be Equal    ${rule}[op]    rename
    Should Be Equal    ${rule}[path]    HumanPatient/Gender
    Should Be Equal    ${rule}[to]    SexAtBirth

Broken File On Disk Is Returned With Its Reasons And Raw Text
    [Documentation]    Verification: write { "segment": into the forward pharmacy file by hand,
    ...    then GET it: 422, ConfigInvalid naming the file, raw equals the file text.
    [Tags]    REQ-18
    Write Mapping File By Hand    ${PHARMACY}    { "segment":
    ${response}=    Get Mapping    ${PHARMACY}    status=422
    ${body}=    Set Variable    ${response.json()}
    Reasons Should Have Code    ${body}[reasons]    ConfigInvalid
    Reasons Should Mention    ${body}[reasons]    pharmacy.json
    Should Be Equal    ${body}[raw]    { "segment":

Unknown Ids Are Not Found And Nothing Is Written
    [Documentation]    Verification: PUT /api/mappings/..%2Fenvelope and PUT /api/mappings/nope
    ...    give 404, and no file changes.
    [Tags]    AD-11
    ${before}=    Snapshot Data    ${ROOT}
    Put Mapping    ..%2Fenvelope    {}    404
    Put Mapping    nope    {}    404
    Get Mapping    nope    status=404
    ${after}=    Snapshot Data    ${ROOT}
    Trees Should Be Equal    ${before}    ${after}

Unknown Operation Is Refused And The File Is Unchanged
    [Documentation]    Verification: PUT patient with op copy gives 422 with ConfigInvalid;
    ...    the file bytes are unchanged.
    [Tags]    REQ-19
    ${before}=    Read Mapping File    ${PATIENT}
    ${response}=    Put Mapping    ${PATIENT}
    ...    { "segment": "Patient", "rules": [ { "op": "copy", "path": "HumanPatient/Gender", "to": "SexAtBirth" } ] }
    ...    422
    Reasons Should Have Code    ${response.json()}[reasons]    ConfigInvalid
    Mapping File Should Be Unchanged    ${PATIENT}    ${before}

Rename Without A Target Is Refused And The File Is Unchanged
    [Documentation]    Verification: PUT patient with a rename that has no "to" gives 422;
    ...    the file bytes are unchanged.
    [Tags]    REQ-19
    ${before}=    Read Mapping File    ${PATIENT}
    ${response}=    Put Mapping    ${PATIENT}
    ...    { "segment": "Patient", "rules": [ { "op": "rename", "path": "HumanPatient/Gender" } ] }
    ...    422
    Reasons Should Have Code    ${response.json()}[reasons]    ConfigInvalid
    Mapping File Should Be Unchanged    ${PATIENT}    ${before}

Transaction Rule Overlapping A Segment Rule Is Refused Naming Both
    [Documentation]    Verification: PUT the newrx transaction with a rule on
    ...    Patient/HumanPatient/Gender (the patient segment's path) gives 422 naming both rules;
    ...    the file bytes are unchanged.
    [Tags]    REQ-19    AD-5
    ${before}=    Read Mapping File    ${NEWRX}
    ${edit}=    Replace String    ${before}    "rules": [
    ...    "rules": [\n { "op": "rename", "path": "Patient/HumanPatient/Gender", "to": "Sex" },
    ${response}=    Put Mapping    ${NEWRX}    ${edit}    422
    ${reasons}=    Set Variable    ${response.json()}[reasons]
    Reasons Should Have Code    ${reasons}    ConfigInvalid
    Reasons Should Mention    ${reasons}    mappings/${PATIENT}.json rules[0]
    Reasons Should Mention    ${reasons}    mappings/${NEWRX}.json rules[0]
    Mapping File Should Be Unchanged    ${NEWRX}    ${before}

Valid Save Is Written And Used By The Next Conversion
    [Documentation]    Verification: PUT forward patient with "to" Sex, then convert the 2017071
    ...    sample: 204; the file holds Sex, indented by two spaces; the next conversion is
    ...    cannotConvert naming Sex.
    [Tags]    REQ-20    REQ-21
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    converted    The sample must convert before the edit.
    Put Mapping    ${PATIENT}
    ...    {"segment":"Patient","rules":[{"op":"rename","path":"HumanPatient/Gender","to":"Sex"}]}
    ...    204
    ${saved}=    Read Mapping File    ${PATIENT}
    ${json}=    Evaluate    json.loads($saved)
    Should Be Equal    ${json}[rules][0][to]    Sex
    ${path}=    Mapping Path    ${PATIENT}
    File Should Be Indented By Two Spaces    ${path}
    No Temporary Files Should Remain    ${ROOT}/mappings
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    cannotConvert
    Reasons Should Name    ${result}[reasons]    Sex

Hand Edit On Disk Is Used Without A Restart
    [Documentation]    Verification: edit the forward patient file on disk by hand, then convert:
    ...    the next conversion follows the hand edit, with no restart. Undoing the edit by hand
    ...    makes the sample convert again.
    [Tags]    REQ-21    AD-9
    ${original}=    Read Mapping File    ${PATIENT}
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    converted
    ${edited}=    Replace String    ${original}    "SexAtBirth"    "Sex"
    Write Mapping File By Hand    ${PATIENT}    ${edited}
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    cannotConvert
    Reasons Should Name    ${result}[reasons]    Sex
    Write Mapping File By Hand    ${PATIENT}    ${original}
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    converted
