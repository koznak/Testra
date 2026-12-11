# Testra

**A lightweight, Postman-like API client for Windows, macOS, and Linux.**

Testra covers the everyday HTTP workflow — build a request, organise it in collections, switch
environments, inspect the response — without the weight of a full collaboration suite. It is a
single desktop app with no account, no telemetry, and no cloud dependency: your work lives in a
local SQLite database on your own machine.

![Testra main window, dark theme](docs/images/main-window-dark.png)

<p align="center">
  <em>Request builder · collections · environments · response viewer · history</em>
</p>

| | |
|---|---|
| **Platforms** | Windows · macOS · Linux |
| **UI** | Avalonia 12 (single XAML UI shared by all three) |
| **Stack** | .NET 10 · EF Core · SQLite · CommunityToolkit.Mvvm |
| **Architecture** | Clean Architecture — shared Domain / Application / Infrastructure |
| **License** | [MIT](LICENSE) |

---

## Why another API client?

Most API clients have grown into collaboration platforms. Testra goes the other way: one window,
local data, and the HTTP features you reach for a hundred times a day. No sign-in, no workspace
invites, no sync server between you and your request.

## Features

- **Request builder** — GET, POST, PUT, PATCH, DELETE, HEAD, OPTIONS with query params, headers,
  body, and auth
- **Collections** — folders and saved requests, with explicit dirty/save state so nothing is
  written behind your back
- **Environments** — named environments and `{{variable}}` substitution
- **Auth** — none, bearer token, basic, and API key (header or query)
- **Response viewer** — pretty-printed JSON, raw body, and response headers
- **History** — recent requests, ready to revisit
- **Postman interop** — Collection v2.1 import and export
- **Privacy by default** — everything is local; secrets are protected with DPAPI on Windows and a
  local AES key elsewhere
- **Scenario runner** — the home of the window. Describe a case, review the requests it will send, then see pass or fail. Request is the manual editor, and switching keeps both.

Testra protects literal values in the Auth editor when you save or import a request. Existing
requests are upgraded when saved. Postman exports keep Auth variable references and omit
literal Auth credentials. Review URLs, custom headers, and bodies for secrets before sharing.

### Scenario runner

The app opens on Scenario. Request is the manual editor. Switching between them keeps the draft, the results, and the open request tabs. When you close
the app, Testra stores open tabs and drafts in an encrypted local session and restores them
when you reopen the same workspace.

Write the endpoint, the parameters, and what you expect. Testra asks the model you configure in
Settings for a plan of at most eight HTTP calls, shows that plan, and sends nothing until you press
Run. Status, body text, a header, a JSON path, and a time limit are checked in the app. The response
is not sent back to the model.

The endpoint is any OpenAI-compatible URL, including a local one such as Ollama. The API key stays
on this machine. The draft is told the names of the active environment's variables, and secret
values stay behind `{{placeholders}}` until the request is sent.

Use **Open** and **Save** in Scenario to work with versioned `.testra.json` files.
Use `{{variable}}` placeholders for secrets before saving a scenario you plan to share.
Scenario files contain the step text, including any literal values you entered.

Run a saved plan from the same machine or a CI worker without configuring a model:

```sh
dotnet run --project src/Testra.Cli -- run smoke.testra.json --junit testra-results.xml
```

The CLI uses the local workspace by default. Pass `--environment <name>` to select a saved
environment explicitly and `--database <file>` to use a separate SQLite workspace. CI can set
`TESTRA_VAR_baseUrl` or `TESTRA_VAR_token` to supply request variables for the current process.
These values take precedence over saved variables. Exit codes
are 0 for a passing run, 1 for a failed step, 2 for usage, input, or runtime errors, and 130
for cancellation. The JUnit report includes step numbers and failure counts and omits HTTP content.

Managed runs can set `TESTRA_SCENARIO_ALLOWED_HOSTS` to a comma-separated list of exact
hostnames before starting the desktop app or CLI. Testra checks the resolved host before
each scenario request. With the list configured, scenario requests validate TLS certificates
and stop at redirects. Set `TESTRA_SCENARIO_CONFIRM_HOSTS` to require confirmation
before sending to addresses such as production. The desktop prompts with the resolved
origin. In CI, pass `--confirm-host <name>` for each destination approved for that run.
Both settings apply to scenario execution.

### Deliberately not in v1

Scripts, GraphQL, WebSockets, gRPC, mock servers, generated docs, and cloud sync stay out of this
version. The scenario runner is a reviewed list of HTTP calls, and it is separate from a script host.

### Themes

Both a dark and a light theme ship with the app, and switching is instant. The window above is the
dark theme; the same layout in light:

![Testra main window, light theme](docs/images/main-window-light.png)

The history drawer, reachable from the toolbar or `Ctrl+H`:

![History panel](docs/images/history-panel.png)

> These screenshots are rendered from the UI harness with sample data, so the request names and
> responses are illustrative.

## Measured against Postman

On 10 December 2026 a Release build of Testra (`698fdd5`) and Postman 12.31.6 were cold-started three times each on a Dell XPS 15 9530 (13th Gen Core i9-13900H, 64 GB). The bars are the median. The mark on each bar is the lowest and highest run.

![Cold start and idle memory for Testra and Postman 12.31.6](docs/images/postman-comparison.png)

Testra's window was ready in **3.0 seconds** (2.7–3.5) and was using **212 MB** (207–219) fifteen seconds later. Postman's workspace window was ready in **10.5 seconds** (8.4–12.7) and was using **1,049 MB** (1,047–1,053).

The clock starts at process launch and stops when the main window is visible and showing a workspace. Postman is the whole process tree (five processes on these runs). Testra is the one `Testra.exe`. Memory is the sum of working sets. Opening ten more blank request tabs in Testra, on top of the scratch tab it opens at launch, brought the working set to **242 MB** (238–245). Postman's new-request control could not be driven repeatably on this workspace, so that step is left off the chart.

Testra loaded its local database (`testra.db`, 120 KB). Postman loaded the existing local profile: the workspace store is about 380 KB, inside a 111 MB roaming profile that also holds Chromium cache. The numbers are from this PC on this date, and they cover start time and memory only.

---

## Quick start

**Requirements:** [.NET 10 SDK](https://dotnet.microsoft.com/download)

```bash
git clone https://github.com/koznak/Testra.git
cd Testra
dotnet restore
dotnet build Testra.sln -c Debug
dotnet run --project src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Debug
```

Or open `Testra.sln` in your IDE and run the `Testra.App.Avalonia` project.

For self-contained builds per OS, see [docs/packaging.md](docs/packaging.md).

---

## Keyboard shortcuts

| Shortcut | Action |
|----------|--------|
| `Ctrl+Enter` | Send request |
| `Ctrl+S` | Save request |
| `Ctrl+N` | New scratch tab |
| `Ctrl+P` | Find a saved request |

---

## Where your data lives

A local SQLite database under the OS application-data folder:

| OS | Path |
|----|------|
| Windows | `%LocalAppData%\Testra\testra.db` |
| macOS / Linux | `~/.local/share/Testra/testra.db` |

Workspace data is stored locally. API requests go to their configured destinations, and AI drafting sends the description and active environment variable names to your configured model endpoint. History records request metadata and omits query strings, headers, bodies, and authentication fields from new entries. Deleting the database resets the app.

---

## Solution layout

```
src/
  Testra.Domain/          # Entities, value objects, variable & auth logic
  Testra.Application/     # Use cases, ports, DTOs
  Testra.Infrastructure/  # SQLite, HttpClient, Postman, secret protection
  Testra.App.Avalonia/    # Cross-platform Avalonia UI
tests/
  Testra.Domain.Tests/
  Testra.Application.Tests/
  Testra.Infrastructure.Tests/
docs/
  architecture.md
  packaging.md
```

Dependencies point inward: the UI and Infrastructure depend on Application, which depends on
Domain. Domain depends on nothing. Infrastructure and UI are replaceable without touching the
core rules. Details: [docs/architecture.md](docs/architecture.md).

---

## Building and testing

```bash
dotnet build Testra.sln -c Release
dotnet test Testra.sln
```

The test suite covers Domain, Application, and Infrastructure, and includes NetArchTest rules that
fail the build if a layer starts referencing something it should not.

---

## Roadmap

1. Polish macOS and Linux packaging and signing
2. Optional team sync behind an `IWorkspaceSync` port
3. Scripts, GraphQL, and broader protocol support once the HTTP core is solid

---

## Contributing

Issues and pull requests are welcome.

- Keep Domain free of UI and infrastructure dependencies — the architecture tests enforce this.
- Prefer small, focused changes, and add tests where behaviour changes.
- Match the existing style; `.editorconfig` encodes the formatting rules.

If you are planning something larger than a bug fix, open an issue first so we can agree on the
approach before you write it.

---

## License

Released under the [MIT License](LICENSE). You are free to use, modify, and distribute this
software, including commercially, provided the copyright notice and permission notice are
retained.

Testra is not affiliated with Postman. "Postman" is referenced only to describe the import/export
format it supports.
