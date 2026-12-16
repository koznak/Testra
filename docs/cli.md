# CLI and continuous integration

The CLI uses the same scenario runner as the desktop. Saved tests run without model access. Use the [installation guide](user-guide.md#installation) to find the executable.

## Run a local test

Open two terminals in the repository root or in the extracted CLI package's `Testra` directory. Start the [sample server](../scripts/pilot-api.py) with `python scripts/pilot-api.py` in the first. The server listens on loopback only. In the second terminal, review [the sample scenario](../examples/items.testra.json) and run the appropriate command.

**Windows package**

```powershell
.\Testra.Cli.exe run examples/items.testra.json --approve-origin http://127.0.0.1:28765 --junit items.xml
```

**Linux or macOS package**

```sh
./Testra.Cli run examples/items.testra.json --approve-origin http://127.0.0.1:28765 --junit items.xml
```

**Source checkout**

```sh
dotnet run --project src/Testra.Cli -- run examples/items.testra.json --approve-origin http://127.0.0.1:28765 --junit items.xml
dotnet run --project src/Testra.Cli -- run-suite examples/suite.json --tag smoke --approve-origin http://127.0.0.1:28765 --junit suite.xml
```

Expect one passing step, exit code 0 and a JUnit file for each invocation. Substitute the path to your saved desktop file to check parity. Stop the server with Ctrl+C when done.

## Commands and controls

Use `--help` for the syntax in your build. Substitute your packaged binary for `dotnet run --project src/Testra.Cli --` when running outside the source tree.

| Command | Input |
| --- | --- |
| `run` | A version 1 `.testra.json` plan with up to eight steps |
| `run-suite` | A [manifest](../examples/suite.json) with relative paths. Each scenario gets fresh captures. Repeat `--tag` to include any matching tag. |
| `run-collection` | A Postman collection. Use `--folder` to select a folder and `--data` to supply CSV or JSON iterations. See [migration](migration.md). |

| Option | Purpose |
| --- | --- |
| `--environment <name>` | Use a saved environment from the workspace |
| `--database <file>` | Use a separate SQLite workspace |
| `--junit <file>` | Write a report with step numbers and failure counts |
| `--confirm-host <name>` | Approve a destination that requires confirmation for this run |
| `TESTRA_VAR_<name>` | Override a request variable for the current process |
| `--approve-origin <origin>` | Approve flagged steps for this invocation of run or run-suite, including the exact scheme and non-default port. Repeat for multiple destinations. |

The CLI runs saved plans without an AI provider. Exit codes are `0` for pass, `1` for a failed
step, `2` for a usage, input, or runtime error, and `130` for cancellation.

A host confirmation and an origin approval have different scopes. Test Studio and AI-generated steps can carry `requiresApproval`. Inspect the entire plan before granting an origin. Keep allowed destinations in trusted CI configuration rather than deriving approvals from a submitted test file. See [execution controls](operations.md#running-ai-drafts).

## Example CI step

Use an existing job with a checkout, the .NET 10 SDK and a trusted staging suite. Replace the sample origin and filenames. Configure the environment and secret in the CI platform. A test using `{{token}}` must reference the variable in the appropriate header. The example does not start a server.

```yaml
- name: Run staging smoke suite
  env:
    TESTRA_DATA_HOME: ${{ runner.temp }}/testra
    TESTRA_VAR_baseUrl: https://staging.example.test
    TESTRA_VAR_token: ${{ secrets.TEST_API_TOKEN }}
    TESTRA_SCENARIO_ALLOWED_HOSTS: staging.example.test
  run: dotnet run --project src/Testra.Cli -c Release -- run-suite tests/api/suite.json --tag smoke --approve-origin https://staging.example.test --junit results.xml
```

Use disposable test credentials. Keep unreviewed contributions away from jobs with secrets. Collect the JUnit report even on failure and preserve the CLI exit code. Avoid uploading the workspace, logs and protected key files. A suite can contain setup errors, failed checks and skipped steps. Setup errors take precedence in the exit code.
