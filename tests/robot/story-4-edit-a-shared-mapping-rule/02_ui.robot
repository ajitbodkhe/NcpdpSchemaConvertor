*** Settings ***
Documentation       Mapping editor checks in a real browser (Chromium, through the Browser library).
...                 They automate the story's "manual browser check" row and the editor requirements.
Library             Browser    timeout=15s
Resource            ../resources/mappings.resource
Suite Setup         New Browser    chromium    headless=${HEADLESS}
Test Setup          Open Mapping Editor
Test Teardown       Restore Mapping Files
Test Tags           ui


*** Variables ***
${HEADLESS}         True
${EDITOR}           css=.mapping-editor
${TEXTAREA}         css=textarea[aria-label="Mapping file JSON"]
${SAVE}             css=.mapping-editor .actions button
# The edit pane's heading: the open file's id, plus " (unsaved)" when dirty.
${FILE_HEADING}     css=.mapping-editor section.pane >> nth=1 >> css=h2


*** Test Cases ***
Files Are Offered Grouped By Direction
    [Documentation]    REQ-18 Pick a file: every listed file is offered, grouped by direction.
    [Tags]    REQ-18
    Get Element Count    ${EDITOR} .mapping-group    ==    2
    FOR    ${direction}    IN    ${FORWARD}    ${BACKWARD}
        ${group}=    Set Variable    css=.mapping-group:has(h3:text-is("${direction}"))
        Get Element Count    ${group} button    ==    4
        FOR    ${label}    IN    segment / patient    segment / pharmacy    segment / prescriber    transaction / newrx
            Get Element Count    ${group} >> css=button >> text="${label}"    ==    1
        END
    END

Selecting A Segment Shows Its Rules
    [Documentation]    REQ-18 Show rules: the forward patient file shows its one rename rule.
    [Tags]    REQ-18
    Select Mapping File    ${FORWARD}    segment / patient
    Get Text    ${FILE_HEADING}    contains    ${PATIENT}
    Get Element Count    ${EDITOR} table.rules tbody tr    ==    1
    Get Text    ${EDITOR} table.rules tbody tr >> nth=0    matches    rename\\s+HumanPatient/Gender\\s+SexAtBirth

Selecting A Transaction Shows Its Mounts
    [Documentation]    REQ-18 Show rules: a transaction file also shows its mounts.
    [Tags]    REQ-18
    Select Mapping File    ${FORWARD}    transaction / newrx
    Get Text    ${EDITOR}    contains    Mounts
    ${mounts}=    Set Variable    ${EDITOR} table.rules >> nth=0 >> css=tbody tr
    Get Element Count    ${mounts}    ==    3
    Get Text    ${EDITOR} table.rules >> nth=0    contains    patient
    Get Text    ${EDITOR} table.rules >> nth=0    contains    pharmacy
    Get Text    ${EDITOR} table.rules >> nth=0    contains    prescriber

Refused Save Shows Reasons And Keeps The Edit, Then A Fixed Save Is Confirmed
    [Documentation]    Verification (browser row): open the forward patient segment, enter op
    ...    copy, save: the reason shows and the edit stays on screen, and the file is unchanged.
    ...    Then fix it and save: "Saved" shows.
    [Tags]    REQ-18    REQ-19    REQ-20
    ${original}=    Read Mapping File    ${PATIENT}
    Select Mapping File    ${FORWARD}    segment / patient
    ${broken}=    Replace String    ${original}    "op": "rename"    "op": "copy"
    Fill Text    ${TEXTAREA}    ${broken}
    Get Text    ${FILE_HEADING}    contains    (unsaved)
    Click    ${SAVE}
    Get Text    ${EDITOR}    contains    Not saved
    Get Element Count    ${EDITOR} .reasons li    >    0
    Get Text    ${EDITOR} .reasons    contains    ConfigInvalid
    Get Property    ${TEXTAREA}    value    ==    ${broken}
    Mapping File Should Be Unchanged    ${PATIENT}    ${original}
    Fill Text    ${TEXTAREA}    ${original}
    Click    ${SAVE}
    Get Text    ${EDITOR} .ok    ==    Saved
    Get Text    ${FILE_HEADING}    not contains    (unsaved)

Broken File Opens With Its Reasons And Raw Text
    [Documentation]    REQ-18 Open a broken file: when GET returns 422, the editor shows the
    ...    reasons and the raw text for the user to fix.
    [Tags]    REQ-18
    Write Mapping File By Hand    ${PHARMACY}    { "segment":
    Select Mapping File    ${FORWARD}    segment / pharmacy
    Get Text    ${EDITOR}    contains    fails the load-time checks
    Get Text    ${EDITOR} .reasons    contains    ConfigInvalid
    Get Property    ${TEXTAREA}    value    ==    { "segment":


*** Keywords ***
Open Mapping Editor
    New Page    ${WEB}
    Click    css=nav.views >> text="Mappings"
    Wait For Elements State    ${EDITOR} .mapping-group >> nth=0    visible

Select Mapping File
    [Arguments]    ${direction}    ${label}
    Click    css=.mapping-group:has(h3:text-is("${direction}")) >> css=button >> text="${label}"
    Wait For Elements State    ${TEXTAREA}    visible
