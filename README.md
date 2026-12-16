# Testra — AI-powered API client and test runner

Build HTTP requests, turn them into repeatable tests and investigate regressions on Windows, macOS and Linux. Testra is an **open-source, local-first alternative to Postman** built with .NET 10, Avalonia and SQLite. No Testra account or telemetry. AI is optional.

[Install](docs/user-guide.md#installation) · [User guide](docs/user-guide.md) · [Connect a model](docs/user-guide.md#connect-a-model) · [Move from Postman](docs/migration.md) · [Benchmarks](docs/performance.md)

## Download Testra 1.0.0

[Windows x64 Setup](https://github.com/koznak/Testra/releases/download/v1.0.0/Testra-1.0.0-win-x64-Setup.exe) · [macOS Apple silicon DMG](https://github.com/koznak/Testra/releases/download/v1.0.0/Testra-1.0.0-macOS-arm64.dmg) · [Debian and Ubuntu x64 DEB](https://github.com/koznak/Testra/releases/download/v1.0.0/testra_1.0.0_amd64.deb)

No separate .NET installation required. See the [release page](https://github.com/koznak/Testra/releases/tag/v1.0.0) for portable builds, CLI downloads and checksums. These packages lack publisher signatures. Windows may show a warning and macOS Gatekeeper may block the app. Follow your device's security policy.

![Testra Home with a test goal, import shortcuts and recent requests](docs/images/testra-home.png)

## Try it locally

Choose the desktop or CLI [build for your platform](docs/user-guide.md#installation). CI produces unsigned candidates. To run from source, install the .NET 10 SDK and run these commands.

```sh
git clone https://github.com/koznak/Testra.git
cd Testra
dotnet run --project src/Testra.App.Avalonia
```

**Upgrading an existing workspace?** [Back up the data folder](docs/operations.md#back-up-and-restore) before launching. Older versions may reject the upgraded database.

### Send your first request

In another terminal at the repository root, run `python scripts/pilot-api.py` with Python 3. Paste this into **Home** and select **Continue**.

```sh
curl -X POST http://127.0.0.1:28765/items -H "Content-Type: application/json" -d '{"name":"sample"}'
```

Review the request and select **Send**. Expect HTTP **201** with `id` equal to `7` and `state` equal to `ready`. Follow the [Test Studio exercise](docs/user-guide.md#your-first-test) to turn that response into assertions, trigger a 422 and review a retry.

### Run the same checks in CI

With the sample server running, review the [scenario](examples/items.testra.json) and run the [suite](examples/suite.json) from the repository root.

```sh
dotnet run --project src/Testra.Cli -- run-suite examples/suite.json --tag smoke --approve-origin http://127.0.0.1:28765 --junit suite.xml
```

This approves the loopback origin for this invocation and writes a JUnit report. Stop the server with Ctrl+C when finished. See [CLI and continuous integration](docs/cli.md) for packaged commands, environment selection and exit codes.

## From a test goal to a regression test

1. In **Settings**, enter an OpenAI-compatible **Base URL**, **Model** and **API key** if required. Select **Test connection** before saving. The [setup walkthrough](docs/user-guide.md#connect-a-model) covers OpenAI, local Ollama and custom gateways.
2. Describe the workflow in Home or draft it manually in Scenarios. Review every destination, header, body, capture and assertion before running. The example below sends requests to a public demo API. Use synthetic data.
3. Save the reviewed plan as a `.testra.json` file. Run it again without model access. Inspect a failed assertion, compare it with an available baseline and review any retry before sending.

```text
GET https://jsonplaceholder.typicode.com/posts/1
Expect 200 and $.id = 1. Save $.userId as userId and $.title as postTitle.

POST https://jsonplaceholder.typicode.com/posts
JSON body {"title":"{{postTitle}}","body":"follow-up","userId":{{userId}}}
Expect 201, $.id = 101, $.title = {{postTitle}} and $.userId = {{userId}}.

GET https://jsonplaceholder.typicode.com/users/{{userId}}
Expect 200, $.id = {{userId}}, $.name = Leanne Graham,
$.username = Bret and $.email = Sincere@april.biz.
```

![Testra passing a three-step scenario that captures values from a response and reuses them in later requests](docs/images/scenario-workbench.png)

*Three-step example using sample JSONPlaceholder responses. Testra captures the post title and
author ID, reuses them in a follow-up POST and author lookup, and checks 11 assertions.*

![Investigating a status change from 201 to 422 and reviewing a retry](docs/images/scenario-diagnosis.png)

## Bring an existing API

- [Import a Postman collection](docs/migration.md), inspect compatibility warnings and compare results on a small folder before migrating a suite.
- [Explore requests](docs/user-guide.md#requests-environments-and-history) with environments, authentication, formatted JSON, history, response comparisons and OpenAPI checks.
- [Configure credentials and workspace policies](docs/operations.md). Model calls send selected context to your configured provider. Keep credentials out of prompts, shared files and screenshots.

## Desktop performance

Windows x64, revision `e280b79`, framework-dependent Release build. Each row shows medians for five first launches on one machine. Idle values were measured after approximately five seconds.

| Workspace | Ready time (range) | Idle private memory | Idle working set |
| --- | ---: | ---: | ---: |
| Fresh | 2.84 s (2.73–6.78) | 76.2 MiB | 169.7 MiB |
| 2,000 requests and 20 tabs | 3.39 s (3.21–3.77) | 96.6 MiB | 191.1 MiB |

See the [benchmark report](docs/performance.md) for raw samples, repeat launches, CPU time, methodology and the historical Postman comparison. Results vary by hardware, workload and packaging.

## Project resources

[Architecture](docs/architecture.md) · [Contributing](CONTRIBUTING.md) · [Security reporting](SECURITY.md) · [Change log](CHANGELOG.md) · [Packaging](docs/packaging.md) · [Release checklist](docs/release-checklist.md)

Testra is an independent project distributed under the [MIT License](LICENSE).
