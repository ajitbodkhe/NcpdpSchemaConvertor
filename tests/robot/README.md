# Robot Framework acceptance tests

Acceptance tests written from each story's requirements and Verification table. They check the
running system from outside: the HTTP API and the React app in a real browser (Chromium). Every test
is tagged with the requirement ids it checks, such as `REQ-19` or `AD-11`.

The xUnit tests in `tests/Ncpdp.Converter.Tests` stay the main check of the engine; these tests
cover what xUnit cannot reach: HTTP status codes and bodies, and the editor in a browser.

## Isolation

A run never touches the repository or the servers you run by hand on 7071 and 5173:

- the suite copies `mappings/`, `schemas/` and `samples/` to a temporary folder;
- it builds the API into that folder and starts it on port **7072** with `CONVERTER_ROOT` pointing
  at the copy;
- it starts its own Vite dev server on port **5174**, with `API_TARGET` pointing at 7072;
- each test that edits a mapping file restores the copy afterwards;
- at the end it stops both servers and deletes the folder.

If something already answers on 7072 or 5174, the run stops before any test.

## One-time setup

```bash
cd tests/robot
python3 -m venv .venv
.venv/bin/pip install -r requirements.txt
.venv/bin/rfbrowser init chromium     # downloads Playwright's Chromium (about 110 MB)
```

The .NET SDK, Azure Functions Core Tools (`func`) and the web app's `npm install` are needed too.
The test data is fictitious; do not run these tests against real messages, because the logs keep
request bodies and screenshots.

## Run

```bash
cd tests/robot
.venv/bin/robot --outputdir results/story-4 story-4-edit-a-shared-mapping-rule
.venv/bin/robot --outputdir results/request-size-limit request-size-limit
```

Each folder is one suite with its own isolated API, so run them one at a time (or in sequence in
one script); two at once would both want ports 7072 and 5174.

Then open `results/<suite>/report.html` (summary, and pass/fail per tag) or `log.html` beside it (every step,
with request details and screenshots of failures). The same folder holds `api.log`, `web.log` and
`dotnet-build.log`, the servers' output.

Useful options:

| Option | Effect |
| --- | --- |
| `--include REQ-19` | run only the tests for one requirement |
| `--include api` / `--include ui` | only the HTTP tests, or only the browser tests |
| `--variable HEADLESS:False` | watch the browser tests run |
| `--variable API_BUILD_DIR:../../src/Ncpdp.Converter.Api/bin/output` | reuse an existing API build instead of building |
| `--variable API_PORT:7082 --variable WEB_PORT:5184` | other ports |
| `--variable MAX_REQUEST_BYTES:4096` | the request-size limit for the suite's API (default: the API's 1 MiB) |

The exit code is the number of failed tests, so a pipeline step fails when any test fails.

## Layout

```text
tests/robot/
  requirements.txt                       pinned Python packages
  libraries/ConverterFiles.py            temporary root, file snapshots, format checks
  resources/environment.resource         start and stop the isolated API and web app
  resources/mappings.resource            keywords for /api/mappings and /api/convert
  story-4-edit-a-shared-mapping-rule/    one folder per story
    __init__.robot                       suite setup and teardown
    01_api.robot                         HTTP API tests
    02_ui.robot                          browser tests
  request-size-limit/                    413 for bodies over MAX_REQUEST_BYTES; its API runs with
    __init__.robot                       a 64 KiB limit, to show the setting takes effect
    01_api.robot
```
