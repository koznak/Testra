# Test Studio pilot

Participation is optional. Use only synthetic data. The fixture binds to loopback and
stores no requests. Testra's normal local history still applies. Start in a separate
test workspace. Stop at any time and delete your worksheet if you withdraw.

## Task

Start `python scripts/pilot-api.py`. Use this request in both rounds.

```sh
curl -X POST http://127.0.0.1:18765/items -H "Content-Type: application/json" -d '{"name":"sample"}'
```

The success contract requires HTTP 201 and `$.state` equal to `ready`. A missing or
incorrect name returns 422. Create a repeatable test for the success contract, change
the body to `{}` and demonstrate failure. Correct the payload without changing the
expectations. Save the case and rerun it. Stop the fixture with Ctrl+C.

Alternate which round comes first across participants. Start timing with a blank
request and stop at the first test that passes valid input and detects the wrong input.
Use a clean draft between rounds.

- **Manual** — use the request editor, Add to scenario and the assertion editor.
- **Assisted** — send the request and use Test Studio. Select the observed status
  and add `jsonEquals $.state: ready` on its own line in that case. Select Open in
  Scenarios. Use Explain failure and Review retry for the incorrect body. A retry
  is temporary. Correct the original draft separately before saving. Copilot is
  optional. Review outgoing context and record any provider usage separately.

## Anonymous worksheet

Keep this file local. Only share reviewed, sanitized aggregates with consent. Omit
names, URLs, prompts, responses, tokens and business data. Leave unreported costs
and latency blank. Count a misdiagnosis when a proposed cause contradicts the fixture.

| Round | First useful test (s) | Accepted | Edited | Rejected | Misdiagnoses | Model latency (ms) | Reported cost and currency | Rejection reasons |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Manual | | | | | | | | |
| Assisted | | | | | | | | |

## Evaluation so far

One automated Windows loopback workflow, zero human participants. The interaction
probe exercised a failing POST, corrected the payload in a temporary draft, checked
approval before replay and preserved the original failure. A generated success case
passed in the desktop and in a fresh CLI workspace. The incorrect input failed in
the CLI with exit code 1. The test provider was a fixture. These checks do not
measure developer productivity, production model accuracy, cost or cross-platform UX.

To reproduce the parity check on Windows after building the Release solution, run the following commands.

```powershell
$env:TESTRA_PROBE_CLI = (Resolve-Path src/Testra.Cli/bin/Release/net10.0/Testra.Cli.exe).Path
dotnet run --project scripts/InteractionProbe -c Release
```
