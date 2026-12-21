*** Settings ***
Documentation       HTTP checks for the 413 request-size limit. ${LIMIT} is the suite API's
...                 MAX_REQUEST_BYTES (64 KiB here, set in __init__.robot).
Resource            ../resources/mappings.resource
Test Teardown       Restore Mapping Files
Test Tags           api    TooLarge


*** Test Cases ***
Message Under The Limit Still Converts
    [Documentation]    The 2017071 sample (about 4 KB) is well under the limit and converts.
    ${result}=    Convert Forward Sample
    Should Be Equal    ${result}[outcome]    converted

Convert Body Over The Limit Is Refused With 413
    ${body}=    Json Body Of Size    ${LIMIT + 1}
    ${response}=    POST On Session    api    /convert    data=${body}    headers=${JSON}
    ...    expected_status=413
    Error Should Name The Limit    ${response}

Detect Body Exactly At The Limit Is Accepted
    [Documentation]    The limit is inclusive: a body of exactly MAX_REQUEST_BYTES is read. It is not
    ...    a message, so detect answers 200 with a MalformedXml reason, not 413.
    ${body}=    Json Body Of Size    ${LIMIT}
    ${response}=    POST On Session    api    /detect    data=${body}    headers=${JSON}
    ...    expected_status=200
    Reasons Should Have Code    ${response.json()}[reasons]    MalformedXml

Chunked Detect Body Over The Limit Is Refused With 413
    [Documentation]    A chunked request sends no Content-Length; the API counts the bytes as they
    ...    arrive.
    ${response}=    Post Chunked    ${API}/detect    ${LIMIT + 1}
    Should Be Equal As Integers    ${response}[status]    413
    Should Contain    ${response}[body][error]    ${LIMIT}-byte

Mapping Save Over The Limit Is Refused With 413 And Nothing Is Written
    ${before}=    Snapshot Data    ${ROOT}
    ${body}=    Json Body Of Size    ${LIMIT + 1}
    Put Mapping    ${PATIENT}    ${body}    413
    ${after}=    Snapshot Data    ${ROOT}
    Trees Should Be Equal    ${before}    ${after}


*** Keywords ***
Json Body Of Size
    [Documentation]    A JSON body {"xml":"aaa..."} of exactly the given number of bytes.
    [Arguments]    ${size}
    ${body}=    Evaluate    '{"xml":"' + 'a' * (int($size) - 10) + '"}'
    Length Should Be    ${body}    ${size}
    RETURN    ${body}

Error Should Name The Limit
    [Arguments]    ${response}
    Dictionary Should Contain Key    ${response.json()}    error
    Should Contain    ${response.json()}[error]    ${LIMIT}-byte
