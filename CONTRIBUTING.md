# Contributing to Testra

Use [issues](https://github.com/koznak/Testra/issues) for reproducible bugs and feature proposals. Report sensitive findings through [SECURITY.md](SECURITY.md). Include the commit, OS, architecture, build type, steps, expected behavior and actual result. Replace private traffic with synthetic examples.

## Development

Install the .NET 10 SDK. Python 3 runs the local sample API and packaging checks. PowerShell 7 runs desktop benchmarks.

```sh
dotnet restore Testra.sln
dotnet build Testra.sln -c Release --no-restore
dotnet test Testra.sln -c Release --no-build
dotnet run --project src/Testra.App.Avalonia
```

Use a separate absolute directory for `TESTRA_DATA_HOME` during development. See [architecture](docs/architecture.md) for project boundaries. Test shared behavior in the desktop and CLI. Use the [local exercise](docs/user-guide.md#your-first-test) to reproduce HTTP behavior without external accounts.

## Pull requests

Keep the change focused. Include regression tests, verification commands and any platform gaps. Update the relevant guide and [change log](CHANGELOG.md). Add sanitized screenshots for UI changes and [measurements](docs/performance.md) for performance claims. Check [packaging](docs/packaging.md) when changing bundled files. Never include real keys, databases or private requests.
