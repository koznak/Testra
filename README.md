# Testra

**Open-source, local-first API client with AI-assisted testing.**

Build and debug HTTP requests on Windows, macOS, and Linux. Turn a request or a plain-language
description into a reviewable test scenario, then run the same saved plan from the desktop or
in CI. Testra is [MIT licensed](LICENSE), stores your workspace locally, and requires no account.
AI drafting is optional.

![Testra passing a three-step scenario that captures values from a response and reuses them in later requests](docs/images/scenario-workbench.png)

*Three-step example using sample JSONPlaceholder responses. Testra captures the post title and
author ID, reuses them in a follow-up POST and author lookup, and checks 11 assertions.*

## Moving from Postman

[Try the migration guide](docs/migration.md) with the [two-request sample](examples/postman.json).
Preview collections, environments and globals before saving. Right-click a collection or folder to run
its requests with optional CSV or JSON data. Testra converts a subset of Postman tests locally and
flags unsupported scripts for review. It never runs imported JavaScript.

```sh
dotnet run --project src/Testra.Cli -- run-collection examples/postman.json --folder Posts --data examples/posts.csv --junit results.xml
```

The example sends four GET requests to JSONPlaceholder. Use a clean workspace to avoid variable overrides.

## Quick start

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download), then run:

```sh
git clone https://github.com/koznak/Testra.git
cd Testra
dotnet run --project src/Testra.App.Avalonia
```

See [packaging](docs/packaging.md) for self-contained builds.

## Start from Home

Describe a test goal to open Scenarios, paste a supported cURL command to create an editable
request, or import a Postman collection or OpenAPI document. Testra parses cURL locally and
never invokes a shell. Use Settings to start in Home, the API client, Scenarios, or resume the
last view. The command palette opens with Ctrl+K or Command+K.

![Testra Home with a test goal, import shortcuts and recent requests](docs/images/testra-home.png)

## Ask Copilot about an API

1. Configure a model in Settings. Open a request and select **Copilot**.
2. Choose **Ask** for an explanation or **Suggest** for test ideas. Select only the context
   you want to share. **Fields** chooses response paths and types without sending values.
   Pin keeps a snapshot as you switch tabs. Refresh updates it and clears the selection.
3. Review the exact prompt and destination before sending it to the model. Masking can
   miss sensitive text, so check your question and the excerpts. Numbered citations open
   the shared evidence. **Draft scenario** takes your goal into the scenario editor.
4. To propose changes, unpin, select **Request**, and choose **Edit**. Review each field,
   then reject, apply selected changes, or open an unsaved copy. Save in the editor.
   A changed URL retains authentication and headers, so verify the destination.
   Applying changes never sends an HTTP request. Undo is available in the open panel
   until the edited request changes or the panel closes.

Chat stays in memory by default. **Keep local history** stores protected questions, answers
and cited excerpts per workspace, limited to the most recent 30 turns and a serialized
size budget of 500 KB. Delete an exchange, clear the conversation, or turn history off to
remove the saved file. Set `TESTRA_AI_ASSISTANT=0` before launch to hide Copilot.

## Generate and review tests

Choose **Test Studio** on a request with a URL and a text or empty body. Use explicit
headers and variable references for credentials. Send the request first to include
observations. A changed request or environment invalidates these samples. **Insights**
can assert or capture a JSON field, compare responses, ignore a path or prepare a
Copilot suggestion.

Review the evidence, edit expected results and inspect payload changes. Inferred
4xx responses and duplicate submission conflicts are assumptions. Each selected case
can send a separate request. Duplicate cases send twice.

- **Open in Scenarios** previews up to eight requests before replacing the draft.
- **Export suite** saves independent cases after review. Check for literal secrets
  and personal data in requests and selected values. Use Scenarios → Open suite
  to review individual cases. Review CI example provides a placeholder template.
- **Explain failure** shows local evidence. **Review retry** edits a temporary body
  and replays the prefix through the failed step with separate approvals. Earlier
  writes can repeat. Original results and assertions stay intact.

### Diagnose a scenario regression

After a successful run, **Baseline** lets you pin its summary on this device. Unpinned
comparisons use the latest matching successful run from the current session. Matching
requires the same workspace, environment ID and scenario definition. Comparison stops
at a changed or unavailable destination origin. Edits to a scenario create a different
comparison key. Changing an environment value in place keeps its environment ID.

**Explain failure** identifies failed checks, earlier steps and variable sources. Look
for a change in HTTP status, a previously passing check, a different variable source or
a path present in only one JSON sample. Durations are individual measurements. A
difference alone does not identify the cause. Review **Failure** and **Baseline**
separately before sending either evidence excerpt to Copilot. Expected and actual
assertion values stay in the local diagnosis.

![Failure details showing a change from HTTP 201 to 422 and a reviewed retry](docs/images/scenario-diagnosis.png)

Pins use Testra's local secret protection. They include timestamps, fingerprints,
status, timing, check results, source labels and sampled paths and types. They omit
bodies, variable values and resolved URLs. Up to 20 pins are supported per workspace.
Use **Baseline → Remove pin** to delete a saved pin. Retries never replace it.

Try the [offline exercise and evaluation worksheet](docs/test-studio-pilot.md).

## Build and debug HTTP requests

Organize requests in collections and folders, switch environments, and reuse values with
`{{variables}}`. The editor supports common HTTP methods, query parameters, headers, raw and
form bodies, and bearer, basic, and API-key authentication. Inspect status, timing, and headers,
search the response preview, or expand nested objects in the JSON tree.

Use **Add to scenario** to turn the current request into an editable test step. Postman Collection
v2.1 import and export help you move collections between tools. Exports keep Auth variable references
and omit literal values from the Auth editor.

![Testra request editor and response viewer in dark theme](docs/images/main-window-dark.png)

<details>
<summary>Light theme and request history</summary>

![Testra request editor with an expandable JSON response in light theme](docs/images/main-window-light.png)

![Testra request editor with history open](docs/images/history-panel.png)

</details>

Screenshots show the current Testra UI with sample data.

## Workspace AI policy

`TESTRA_AI_WORKSPACE_POLICY` accepts JSON keyed by workspace ID. For example, replace
the example ID below with your own before starting the desktop or CLI.

```json
{"11111111-1111-1111-1111-111111111111":{"enabled":true,"allowEdits":false,"allowGeneratedWrites":false,"modelOrigins":"http://localhost:11434"}}
```

This limits model sharing to local Ollama, disables Copilot edits and blocks marked AI steps
using methods other than GET, HEAD and OPTIONS in that workspace. Global origin restrictions
still apply. Invalid policy JSON disables workspace AI operations. The connection test in
Settings uses the global provider restriction and sends a fixed ping without workspace data.
Existing unmarked files, manual requests and trusted user changes remain under user control.

## Running AI drafts

Newly drafted steps carry a `requiresApproval` flag through saving, editing and reopening.
Testra asks before each flagged step, after resolving variables. The desktop shows the method,
origin and environment. Redirects and Host overrides are disabled for those steps.
For CLI runs, review the file first and pass `--approve-origin https://staging.example.com`
for each approved origin, including a non-default port. This authorizes all flagged steps at
that origin for this invocation. The host allowlist still applies. Older files lack this marker.
Treat all files as untrusted because anyone editing a file can remove the flag.

## Model profiles

In **Settings**, enter a profile name, endpoint and model. **Store** saves a protected local
snapshot including the key, timeout and streaming preference. Select a saved profile to load it.
**Use Ollama** fills the local compatible endpoint and clears the key. Supply an installed model
name, then test the connection. Changing endpoints clears the previous key.
**Save changes** activates the current values. **Remove** deletes the stored snapshot only.
To clear the active key too, erase it and save changes.

Set `TESTRA_AI_ALLOWED_ORIGINS` before starting Testra to restrict connections to a comma-separated
list of exact HTTP(S) origins, for example `http://localhost:11434,https://models.example.org`.
Include non-default ports and omit paths. This applies to both drafts and connection tests.

## Model streaming

In **Settings**, enable **Stream model responses** for OpenAI-compatible chat endpoints that
send server-sent events. Test the connection before saving. The default stays off for older
providers. Testra shows progress during generation, accepts only a completed draft and displays
token counts when supplied. The model timeout defaults to 90 seconds and covers the full stream.

The first launch upgrades the local SQLite settings to schema version 3. Back up your workspace
before opening it if you need to return to a version 2 build. Older builds reject version 3.

## Draft, review, and run scenarios

1. Open **Scenario**. Add a request manually or configure an OpenAI-compatible endpoint in **Settings**, including a local provider such as Ollama, and draft a plan from a description.
2. Review and edit the plan before selecting **Run**. A plan supports up to eight HTTP steps, assertions for status, body text, headers, JSON paths, and duration, and captures that pass values to later steps.
3. Inspect expected and actual values for failed assertions. Use **Open in Request** to debug a step in the manual editor.
4. Save the plan as a versioned `.testra.json` file. Use variable references for credentials before sharing the file or checking it into Git.

Testra opens in Scenario by default. Choose **Settings → Startup view** to start in Request instead.
The app restores open tabs, drafts, and the request/response split across restarts.

### Run a saved scenario in CI

```sh
dotnet run --project src/Testra.Cli -- run smoke.testra.json --junit testra-results.xml
```

| Option | Purpose |
| --- | --- |
| `--environment <name>` | Use a saved environment from the workspace |
| `--database <file>` | Use a separate SQLite workspace |
| `--junit <file>` | Write a report with step numbers and failure counts |
| `--confirm-host <name>` | Approve a destination that requires confirmation for this run |
| `TESTRA_VAR_<name>` | Override a request variable for the current process |

The CLI runs saved plans without an AI provider. Exit codes are `0` for pass, `1` for a failed
step, `2` for a usage, input, or runtime error, and `130` for cancellation.

## Privacy and managed runs

Testra stores workspace data in local SQLite and protects saved Auth credentials and desktop
session drafts. New history entries omit query strings, headers, bodies, and Auth values.
Older history entries can still contain request data. Postman and scenario files can contain
literal values entered in URLs, custom headers, or bodies, so review them before sharing.

API calls go to the selected destinations. **Draft** previews the model, endpoint and exact
prompt text. Check for sensitive information before selecting **Send to model**. Testra masks
common credential patterns and literal URL query values, but pasted text can still contain
secrets. You can exclude environment names in the dialog or set `TESTRA_AI_VARIABLE_NAMES=0`
before startup. Stored variable values and response bodies are excluded from automatic context.
The preview also offers separate, default-off choices for the active request method and path
(without query or fragment), documented status codes, sampled top-level schema fields, and the last response status and sampled
JSON field names and types. Inspect paths and property names for identifiers before sharing.
Values, headers and raw bodies are excluded from these attachments. Large, truncated or invalid
responses contribute only their status and an omission notice.

Use the final model endpoint directly because provider redirects are disabled. Cancelled,
invalid or oversized drafts leave the existing plan intact. Review valid drafts before running.

Set `TESTRA_SCENARIO_ALLOWED_HOSTS` to a comma-separated list of exact scenario destinations.
Set `TESTRA_SCENARIO_CONFIRM_HOSTS` to require approval before sending to selected hosts.
Managed scenario requests stop at redirects and validate TLS certificates for HTTPS.
The desktop prompts with the resolved origin. For CI, use `--confirm-host`.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+Enter` | Send in the API client or review the prompt in Copilot |
| `Ctrl+K` | Open the command palette |
| `Ctrl+S` | Save request |
| `Ctrl+N` | Open scratch tab |
| `Ctrl+P` | Find a saved request |
| `Ctrl+F` | Find text in the response preview |
| `Ctrl+H` | Toggle request history |

## Performance

On Windows, Testra defaults to software rendering to reduce graphics memory use.
For GPU acceleration on high-resolution displays or graphics-heavy workloads, set
`TESTRA_RENDERER=auto` before launching to restore Avalonia’s platform selection.
Other platforms retain their native defaults. Startup overlaps service registration
and SQLite initialization with window creation.

In a Windows fixture with 2,000 requests and 20 restored tabs, the startup
and collection-rendering changes reduced median first-launch readiness from
8.70 seconds to 2.58 seconds and post-ready working set from 779 MiB to
232 MiB. See the [reproducible performance measurements](docs/performance.md).

## Measured against Postman

On 10 December 2026 a Release build of Testra (`698fdd5`) and Postman 12.31.6 were cold-started three times each on a Dell XPS 15 9530 (13th Gen Core i9-13900H, 64 GB). The bars are the median. The mark on each bar is the lowest and highest run.

![Cold start and idle memory for Testra and Postman 12.31.6](docs/images/postman-comparison.png)

Testra's window was ready in **3.0 seconds** (2.7–3.5) and was using **212 MB** (207–219) fifteen seconds later. Postman's workspace window was ready in **10.5 seconds** (8.4–12.7) and was using **1,049 MB** (1,047–1,053).

The clock starts at process launch and stops when the main window is visible and showing a workspace. Postman is the whole process tree (five processes on these runs). Testra is the one `Testra.exe`. Memory is the sum of working sets. Opening ten more blank request tabs in Testra, on top of the scratch tab it opens at launch, brought the working set to **242 MB** (238–245). Postman's new-request control could not be driven repeatably on this workspace, so that step is left off the chart.

Testra loaded its local database (`testra.db`, 120 KB). Postman loaded the existing local profile: the workspace store is about 380 KB, inside a 111 MB roaming profile that also holds Chromium cache. The numbers are from this PC on this date, and they cover start time and memory only.

## Development

Testra uses Avalonia, .NET, EF Core, and SQLite. The desktop app and CLI share the application,
domain, and infrastructure layers. See [architecture](docs/architecture.md) for details.

```sh
dotnet build Testra.sln -c Release
dotnet test Testra.sln
```

## Contributing

Issues and pull requests are welcome. Keep changes focused and include tests for behavior
changes. For larger features, open an issue to discuss the approach.

## License

Testra is open source under the [MIT License](LICENSE). Testra is an independent project.
Postman is referenced for collection-format compatibility and benchmark context.

### OAuth profiles

Set `TESTRA_OAUTH_PROFILES` to the path of a local JSON file, or place `oauth-profiles.json` beside the default workspace database.

```json
{
  "profiles": {
    "staging": {
      "grant": "authorization_code",
      "clientId": "testra-desktop",
      "authorizationEndpoint": "https://login.example.test/authorize",
      "tokenEndpoint": "https://login.example.test/token",
      "origins": ["https://api.example.test"],
      "scope": "read write"
    }
  },
  "collectionDefaults": {}
}
```

Enter the profile name in the request Auth tab (Auth type **None**) or in a scenario step. Use `-` to opt out of a collection default. Collection defaults map collection IDs to profile names. Desktop sends open the system browser when sign-in is needed. Register a loopback redirect for `http://127.0.0.1:<port>/callback/` with your provider. Tokens remain in memory for the app session.

For CI, configure the same profile name in a separate file with `"grant": "client_credentials"` and `"secretEnvironmentVariable": "TESTRA_OAUTH_CLIENT_SECRET"`. Supply the secret through the CI environment. OAuth requests validate TLS and stop at redirects.

### OpenAPI contract checks

Select **OpenAPI** to review and import selected operations from a local OpenAPI 3.0 or 3.1 JSON or YAML file. The importer groups requests by tag, sets a collection `baseUrl` when the document declares an absolute server, and supports local, non-recursive references. You can assign an existing OAuth profile during import.

Send an imported request to validate its JSON response against the documented status, media type and schema. **Add to scenario** carries the contract and a documented success check into the saved plan. Supply path variables and `baseUrl` from the active environment or `TESTRA_VAR_` values when running a standalone scenario.

### Run a suite in CI

Save a version 1 suite manifest next to its scenario files. Entries run in order, with fresh captures for each scenario.

```json
{"version":1,"scenarios":[{"path":"smoke.testra.json","tags":["smoke"]},{"path":"checkout.testra.json","tags":["regression"]}]}
```

```sh
dotnet run --project src/Testra.Cli -- run-suite suite.json --tag smoke --junit suite-results.xml
```

Repeat `--tag` to include any of the listed tags. The combined JUnit report distinguishes setup errors, failed checks and unexecuted steps. The single-scenario exit codes also apply to suites, with setup errors taking precedence over test failures.

Example step for an existing GitHub Actions job with the .NET 10 SDK installed:

```yaml
- name: Run API smoke tests
  env:
    TESTRA_VAR_baseUrl: ${{ vars.API_BASE_URL }}
    TESTRA_VAR_token: ${{ secrets.API_TOKEN }}
  run: dotnet run --project src/Testra.Cli -- run-suite tests/api/suite.json --tag smoke --junit suite-results.xml
```

### Compare responses

Open **Compare** after sending a request and select **Capture current as baseline**. Send a second request, then open **Compare** again. Select a changed path to view both values. Enter JSON paths to ignore, such as `$.timestamp`, and list any response headers to compare. For supported baseline values, **Add baseline assertion to scenario** creates a request step with a reusable assertion.

Baselines stay in memory unless you explicitly save a snapshot. Review the response body and selected headers before sharing a snapshot.
