*** Settings ***
Documentation       Keywords for the mapping-file API (/api/mappings) and for converting the sample.
Library             Collections
Library             OperatingSystem
Library             String
Library             RequestsLibrary
Resource            environment.resource


*** Variables ***
${FORWARD}              2017071-to-2023011
${BACKWARD}             2023011-to-2017071
${PATIENT}              ${FORWARD}/segments/patient
${PHARMACY}             ${FORWARD}/segments/pharmacy
${NEWRX}                ${FORWARD}/transactions/newrx
${FORWARD_SAMPLE}       samples/2017071/newrx-sample.xml
&{JSON}                 Content-Type=application/json


*** Keywords ***
Get Mapping
    [Arguments]    ${id}    ${status}=200
    ${response}=    GET On Session    api    /mappings/${id}    expected_status=${status}
    RETURN    ${response}

Put Mapping
    [Arguments]    ${id}    ${text}    ${status}
    ${response}=    PUT On Session    api    /mappings/${id}    data=${text}    headers=${JSON}
    ...    expected_status=${status}
    RETURN    ${response}

Read Mapping File
    [Arguments]    ${id}
    ${path}=    Mapping Path    ${id}
    ${text}=    Get File    ${path}
    RETURN    ${text}

Write Mapping File By Hand
    [Arguments]    ${id}    ${text}
    ${path}=    Mapping Path    ${id}
    Create File    ${path}    ${text}

Convert Forward Sample
    ${xml}=    Get File    ${ROOT}/${FORWARD_SAMPLE}
    ${body}=    Create Dictionary    xml=${xml}
    ${response}=    POST On Session    api    /convert    json=${body}    expected_status=200
    RETURN    ${response.json()}

Reasons Should Have Code
    [Arguments]    ${reasons}    ${code}
    ${codes}=    Evaluate    [r['code'] for r in $reasons]
    Should Contain    ${codes}    ${code}

Reasons Should Mention
    [Documentation]    Passes when some reason's message, path, file or rule contains the text.
    [Arguments]    ${reasons}    ${text}
    ${all}=    Evaluate    ' | '.join(' '.join(str(v) for v in r.values() if v is not None) for r in $reasons)
    Should Contain    ${all}    ${text}

Reasons Should Name
    [Documentation]    Like Reasons Should Mention, but the name must stand alone: Sex, not SexAtBirth.
    [Arguments]    ${reasons}    ${name}
    ${all}=    Evaluate    ' | '.join(' '.join(str(v) for v in r.values() if v is not None) for r in $reasons)
    Should Match Regexp    ${all}    \\b${name}\\b

Mapping File Should Be Unchanged
    [Arguments]    ${id}    ${before}
    ${after}=    Read Mapping File    ${id}
    Should Be Equal    ${after}    ${before}    The file on disk changed.    values=False
