# Testra user guide

Start with [installation](#installation) and [a local test](#your-first-test). For AI features, follow [model setup](#connect-a-model). For automated runs, see the [CLI guide](cli.md). The [operations guide](operations.md) covers backups, privacy, API credentials and organizational controls.

## Installation

Choose an installer from [GitHub Releases](https://github.com/koznak/Testra/releases/latest). Download the corresponding SHA-256 manifest and verify the digest before installation. No Testra account or separate .NET runtime is required.

- **Windows x64** — Run the Setup executable and open Testra from Start. To uninstall, use Installed apps.
- **macOS Apple silicon** — Open the DMG, drag Testra to Applications and eject the disk image. To uninstall, remove the application from Applications.
- **Debian or Ubuntu x64** — Open a terminal in Downloads and run `sudo apt install ./testra_1.0.0_amd64.deb`. Launch from the applications menu or run `testra`. To uninstall, run `sudo apt remove testra`.

Version 1.0.0 has no verified publisher signatures. Windows may warn you. The Mac app uses an ad hoc signature and lacks Apple notarization. Gatekeeper may block it. Follow your organization's software approval process. Back up workspace data separately before uninstalling.

### Portable desktop and CLI

| Target | Self-contained archive suffix | Desktop executable | CLI executable |
| --- | --- | --- | --- |
| Windows x64 | `win-x64.zip` | `Testra.exe` | `Testra.Cli.exe` |
| Linux x64 | `linux-x64.tar.gz` | `./Testra` | `./Testra.Cli` |
| macOS Apple silicon | `osx-arm64.tar.gz` | `./Testra` | `./Testra.Cli` |

1. Download the desktop or CLI archive and `SHA256SUMS-<rid>.txt` from the matching release.
2. Compare the archive digest with its manifest. For example, on Windows run `Get-FileHash .\Testra-desktop-win-x64.zip -Algorithm SHA256`. On Linux use `sha256sum -c SHA256SUMS-linux-x64.txt` with both archives present. On macOS use `shasum -a 256 -c SHA256SUMS-osx-arm64.txt`. A matching digest checks integrity. Verify the source of the artifact separately.
3. Extract each product into a different empty directory. Both archives have a top-level `Testra` folder. Keep its files together and start the executable from that folder. The self-contained packages include .NET. A framework-dependent build needs the matching .NET 10 runtime.
4. If the OS blocks execution, check the source and signing policy with your administrator. For upgrades, [back up first](operations.md#back-up-and-restore).

## Your first test

This exercise uses only your own machine. It requires Python 3 for a small sample server. Run the following from the repository root or an extracted package's `Testra` folder. Keep this terminal open.

```sh
python scripts/pilot-api.py
```

Use `python3` if needed. If Windows reserves the port or another service uses it, start the server with `--port 28766` and replace `28765` in the request, a local copy of the sample scenario and the CLI approval arguments. In Testra, go to **Home**, paste this single line and select **Continue**.

```sh
curl -X POST http://127.0.0.1:28765/items -H "Content-Type: application/json" -d '{"name":"sample"}'
```

Testra parses supported cURL options locally. It opens an editable request without running a shell command or contacting the server. Check the method, URL, headers and body. Select **Send**. Expect HTTP **201** and a JSON body with `id` equal to `7` and `state` equal to `ready`.

1. Choose **Test Studio** and select the observed status. Edit that case's expectations to contain these three lines.

   ```text
   status 201
   jsonEquals $.id: 7
   jsonEquals $.state: ready
   ```

2. Choose **Open in Scenarios**, inspect the preview and open the draft. This replaces the current scenario. Save any existing work first.
3. Select **Run**, verify the loopback destination and approve the request. All three checks should pass. **Save** the plan as `items.testra.json` in a writable folder.
4. Replace the step body with `{}` and run again. Expect HTTP **422**. Choose **Explain failure**. In the temporary body, restore `{"name":"sample"}`, then **Review retry**. The retry should pass. The original draft and failure remain intact.
5. Reopen the saved passing plan or correct the original draft before saving. A body change creates a different baseline key. See [regression diagnosis](#diagnose-a-scenario-regression) for comparisons of unchanged plans.

Run the [CLI exercise](cli.md#run-a-local-test) while the server is running. Press Ctrl+C in its terminal when finished.

## Connect a model

Model access is optional. **API key** in Settings authenticates the model provider. **Auth** inside a request authenticates the API under test. Keep those credentials separate.

Open **Settings** and locate **Saved profiles**, **Base URL**, **Model** and **API key**. Choose a provider you trust. Testra sends a Chat Completions request containing system and user messages and `temperature=0`. The provider must support these parameters. Testra appends `/chat/completions` unless the URL already ends with that path. It does not follow provider redirects. Use the final HTTPS address for remote providers. Omit embedded credentials, query strings and fragments.

| Provider | Base URL | Model | API key |
| --- | --- | --- | --- |
| OpenAI | `https://api.openai.com/v1` | A Chat Completions model ID your project can use | Your project API key |
| Local Ollama | `http://localhost:11434/v1` | Exact installed model name including its tag | Empty if the local service accepts anonymous access |
| Compatible gateway | Its administrator-provided API root, including any version prefix | ID exposed by the gateway | Token accepted as a Bearer credential |

### Hosted setup

1. Obtain a dedicated project key from your provider. For OpenAI, use the [API key instructions](https://help.openai.com/en/articles/4936850-where-do-i-find-my-openai-api-key) and [API keys page](https://platform.openai.com/api-keys). Check API access, spending limits and the [model's Chat Completions support](https://platform.openai.com/docs/api-reference/chat/create) before testing.
2. Enter the **Base URL** first. Editing it clears the previous key. Enter the **Model** identifier exactly as provided.
3. Paste the key alone into **API key**. Testra adds the Bearer prefix. Never paste keys in a test goal, prompt, issue, URL or sample file.
4. Leave streaming off for the first test. Select **Test connection**. This sends a short fixed ping with the current settings and may incur provider charges. A successful response verifies connectivity. Structured drafting still depends on the model.
5. Select **Save changes** to activate the settings. To keep a reusable copy, enter a unique **Profile name** and select **Store** before saving.

### Local setup

Start your local model server and install a chat model. For Ollama, check the [compatible API instructions](https://docs.ollama.com/api/openai-compatibility). Use **Use Ollama** to fill the loopback URL. This clears the previous key and model and turns streaming on. Enter the installed model ID. Test, then save. When working offline, confirm the selected endpoint and model are local before sharing any context.

### Test a draft

Open **Scenarios** and enter the following goal while the sample server is running.

> Send a POST to http://127.0.0.1:28765/items with JSON body {"name":"sample"}. Expect status 201 and check that $.state equals ready. Capture $.id as itemId.

Select **Draft**. Review the endpoint and complete prompt. Deselect unnecessary context. Only select **Send to model** after checking the content. A hosted model sees the prompt, including any URLs you type. Review the generated plan before **Run**. The model does not need access to your loopback service.

### Manage profiles and keys

**Store** saves a protected local snapshot of the endpoint, model, key, timeout and streaming option. Selecting a profile loads it into the editor. **Save changes** activates the editor values. Select an existing profile before overwriting it. **Remove** deletes the saved copy only. To retire a key, revoke it at the provider, update or remove all stored copies, and clear or replace the active key and save. Recheck the connection.

The model timeout accepts 1–600 seconds and defaults to 90. It applies to the full response. Turn on **Stream model responses** for endpoints supporting server-sent events. Incomplete or invalid output is rejected. For endpoint restrictions, see [operations](operations.md).

## Navigate the workspace

Describe a test goal to open Scenarios, paste a supported cURL command to create an editable
request, or import a Postman collection or OpenAPI document. Testra parses cURL locally and
never invokes a shell. Use Settings to start in Home, the API client, Scenarios, or resume the
last view. The command palette opens with Ctrl+K or Command+K.

![Testra Home with a test goal, import shortcuts and recent requests](images/testra-home.png)

Settings → **Startup view** offers Home, Resume, Scenario or Request. Home is the default for new workspaces. Resume uses the last view where available. Select **Collections** to toggle the sidebar. Drag the divider to resize the request and response panes.

## Requests, environments and history

Organize requests in collections and folders, switch environments, and reuse values with
`{{variables}}`. The editor supports common HTTP methods, query parameters, headers, raw and
form bodies, and bearer, basic, and API-key authentication. Inspect status, timing, and headers,
search the response preview, or expand nested objects in the JSON tree.

Use **Add to scenario** to turn the current request into an editable test step. Postman Collection
v2.1 import and export help you move collections between tools. Exports keep Auth variable references
and omit literal values from the Auth editor.


Select the environment control in the top bar and open its settings. Create a test environment, enter a name such as `Local`, and add an enabled variable named `baseUrl` with value `http://127.0.0.1:28765`. Choose **Save changes**, then select that environment. Change the sample URL to `{{baseUrl}}/items`. Check the active environment every time you switch targets.

Use **Params** for query parameters and **Headers** for custom headers. In **Body**, choose JSON for the sample payload. Set **Auth** to None for this local example. Save a reusable request in a collection. Use **History** to revisit recent work. Request history deliberately omits some details, so use saved requests or scenarios for exact replay. See the [migration guide](migration.md) for Postman collections, folders and data-driven runs.

### OpenAPI contract checks

Select **OpenAPI** to review and import selected operations from a local OpenAPI 3.0 or 3.1 JSON or YAML file. The importer groups requests by tag, sets a collection `baseUrl` when the document declares an absolute server, and supports local, non-recursive references. You can assign an existing OAuth profile during import.

Send an imported request to validate its JSON response against the documented status, media type and schema. **Add to scenario** carries the contract and a documented success check into the saved plan. Supply path variables and `baseUrl` from the active environment or `TESTRA_VAR_` values when running a standalone scenario.

### Compare responses

Open **Compare** after sending a request and select **Capture current as baseline**. Send a second request, then open **Compare** again. Select a changed path to view both values. Enter JSON paths to ignore, such as `$.timestamp`, and list any response headers to compare. For supported baseline values, **Add baseline assertion to scenario** creates a request step with a reusable assertion.

Baselines stay in memory unless you explicitly save a snapshot. Review the response body and selected headers before sharing a snapshot.

A comparison snapshot is a response you explicitly select. A scenario pin stores a summary of a passing run. They have separate storage and purposes.

## Write a scenario by hand

Select **Add to scenario** on a request. Expand the step and review the URL, headers, body, assertions and captures. Enter one rule per line. These examples demonstrate syntax. Adapt the expected values to the API.

| Check | Example |
| --- | --- |
| Exact HTTP status | `status 201` |
| Status family | `statusClass 2xx` |
| JSON value | `jsonEquals $.state: ready` |
| Text in response | `bodyContains ready` |
| Exact header | `headerEquals Content-Type: application/json` |
| Duration in milliseconds | `durationUnder 1000` |

To chain requests, put `$.id -> itemId` in the first step's captures. On an API with a matching GET route, use `{{baseUrl}}/items/{{itemId}}` in the next step and check `jsonEquals $.id: {{itemId}}`. The included pilot server implements POST only. Capture dependencies must stay inside one plan. Each plan supports up to eight steps. Split independent cases into a suite. A failed assertion can be followed by additional requests, so review every write before starting.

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

![Failure details showing a change from HTTP 201 to 422 and a reviewed retry](images/scenario-diagnosis.png)

Pins use Testra's local secret protection. They include timestamps, fingerprints,
status, timing, check results, source labels and sampled paths and types. They omit
bodies, variable values and resolved URLs. Up to 20 pins are supported per workspace.
Use **Baseline → Remove pin** to delete a saved pin. Retries never replace it.

Try the [offline exercise and evaluation worksheet](test-studio-pilot.md).

Save the suite through **Export suite**, select an empty destination and note the generated subfolder. **Scenarios → Open suite** opens one entry for review. Use the [CLI](cli.md) to run the whole suite. The [pilot exercise](test-studio-pilot.md) includes a repeatable failure.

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

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Local request fails | Keep the Python process running. Check port 28765, POST, the JSON body and the selected environment. |
| Model returns 401 or 403 | Check that the endpoint belongs to your provider, then verify the raw key and model permissions. Changing the URL clears the key. |
| Model returns 404 | Verify the model ID and final chat route. Avoid duplicated version prefixes. |
| Model returns 429 | Check provider rate limits and quota before retrying. |
| Ping works but a draft fails | Try a shorter goal and turn streaming off. Confirm support for the required request parameters and structured JSON output. |
| Empty or incomplete stream | Check the model timeout, server-sent events support and provider logs. Avoid sharing credentials in logs. |
| Copilot is hidden or disabled | Check `TESTRA_AI_ASSISTANT`, the workspace policy and configured model origins with your administrator. |
| An observation disappeared | Send the edited request again in the correct environment. Oversized or incomplete JSON may have no selectable paths. |
| A pin is missing | Check the original plan, workspace and environment. A change to the saved request or expectations can change the comparison key. |
| Protected data cannot be read | Check the original OS account and data folder. Preserve the old files before changing anything. See [recovery](operations.md#back-up-and-restore). |
