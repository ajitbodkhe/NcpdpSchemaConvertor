*** Settings ***
Documentation       Request-size limit: POST /api/convert, POST /api/detect and PUT /api/mappings/{id}
...                 answer 413 { error } for a body over MAX_REQUEST_BYTES
...                 (contract.yaml components/responses/TooLarge). The suite's API runs with a
...                 64 KiB limit, so the tests also show that the setting changes the limit.
Resource            ../resources/environment.resource
Suite Setup         Start Test Environment
Suite Teardown      Stop Test Environment
Test Tags           request-size-limit


*** Variables ***
${MAX_REQUEST_BYTES}    65536
