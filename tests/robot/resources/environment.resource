*** Settings ***
Documentation       Starts an isolated converter for the suites: the API and the web app run against a
...                 temporary copy of mappings/, schemas/ and samples/ (CONVERTER_ROOT), on their own
...                 ports, so tests may edit mapping files without touching the repository or the
...                 servers you run by hand on 7071 and 5173.
Library             Process
Library             OperatingSystem
Library             RequestsLibrary
Library             ../libraries/ConverterFiles.py    ${REPO}


*** Variables ***
${REPO}                 ${CURDIR}/../../..
${API_PORT}             7072
${WEB_PORT}             5174
${API}                  http://localhost:${API_PORT}/api
${WEB}                  http://localhost:${WEB_PORT}
${STARTUP_TIMEOUT}      300
# Leave empty to build the API into a temporary folder; or pass a folder that already holds a build,
# e.g. --variable API_BUILD_DIR:src/Ncpdp.Converter.Api/bin/output
${API_BUILD_DIR}        ${EMPTY}
# Request-size limit for the suite's API; empty means the API default (1048576 bytes). A suite can
# set its own value in its __init__.robot Variables section.
${MAX_REQUEST_BYTES}    ${EMPTY}


*** Keywords ***
Start Test Environment
    Port Should Be Free    ${API}/versions
    Port Should Be Free    ${WEB}
    ${root}=    Create Isolated Root
    Set Global Variable    ${ROOT}    ${root}
    ${build}=    Build Api If Needed    ${root}
    Start Process    func    start    --port    ${API_PORT}
    ...    cwd=${build}    env:CONVERTER_ROOT=${root}    env:MAX_REQUEST_BYTES=${MAX_REQUEST_BYTES}    alias=api
    ...    stdout=${OUTPUT DIR}/api.log    stderr=STDOUT
    # --bypass-lock: Vite allows one dev server per project; this one is the suite's own copy.
    Start Process    npm    run    dev    --    --port    ${WEB_PORT}    --strictPort    --bypass-lock
    ...    cwd=${REPO}/web    env:API_TARGET=http://localhost:${API_PORT}    alias=web
    ...    stdout=${OUTPUT DIR}/web.log    stderr=STDOUT
    Wait Until Url Responds    ${API}/versions    ${STARTUP_TIMEOUT}
    Wait Until Url Responds    ${WEB}    ${STARTUP_TIMEOUT}
    Create Session    api    ${API}
    ${limit}=    Evaluate    int($MAX_REQUEST_BYTES or 1048576)
    Set Global Variable    ${LIMIT}    ${limit}

Stop Test Environment
    Terminate All Processes    kill=True
    Remove Isolated Root    ${ROOT}

Build Api If Needed
    [Arguments]    ${root}
    IF    $API_BUILD_DIR
        RETURN    ${API_BUILD_DIR}
    END
    ${build}=    Set Variable    ${root}/api-build
    ${result}=    Run Process    dotnet    build    ${REPO}/src/Ncpdp.Converter.Api
    ...    -o    ${build}    -nodeReuse:false    -v    q
    ...    stdout=${OUTPUT DIR}/dotnet-build.log    stderr=STDOUT    timeout=20 min
    Should Be Equal As Integers    ${result.rc}    0    API build failed; see dotnet-build.log
    RETURN    ${build}

Port Should Be Free
    [Documentation]    Stops the run if something already answers there: the suite must never
    ...    edit files through a server that is not its own.
    [Arguments]    ${url}
    ${status}    ${message}=    Run Keyword And Ignore Error    Wait Until Url Responds    ${url}    2
    Should Be Equal    ${status}    FAIL
    ...    Something already answers at ${url}; stop it or pass other API_PORT / WEB_PORT values.    values=False

Mapping Path
    [Arguments]    ${id}
    RETURN    ${ROOT}/mappings/${id}.json

Restore Mapping Files
    Restore Mappings    ${ROOT}
