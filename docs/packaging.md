# Packaging Testra (Avalonia)

Testra ships as a cross-platform Avalonia desktop app (`Testra.App.Avalonia`).

## Local run

```powershell
dotnet run --project src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Debug
```

## Self-contained publish

### Windows (x64)

```powershell
dotnet publish src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

### macOS (arm64)

```bash
dotnet publish src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Release -r osx-arm64 --self-contained true
```

### Linux (x64)

```bash
dotnet publish src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Release -r linux-x64 --self-contained true
```

Published binaries land under `src/Testra.App.Avalonia/bin/Release/net10.0/<rid>/publish/`.

## CI artifacts

The Build and test workflow tests and publishes the desktop app and CLI on Windows,
Linux, and macOS. It runs the packaged CLI against a local scenario suite and uploads the publish
directories for each target. On Windows, CI starts both desktop packages in
isolated workspaces and prints their installed file sizes. These builds can be downloaded from the workflow run.

Distribution signing and installer packaging require platform signing credentials
and a release configuration. The workflow produces unsigned build artifacts.


## Framework-dependent desktop

Use this smaller package when the target machine already has the .NET 10 runtime.
The self-contained build remains available for machines without the runtime.

```powershell
dotnet publish src/Testra.App.Avalonia -c Release -r win-x64 --self-contained false -o dist/desktop-framework-dependent
```

Use the runtime identifier for your OS and architecture. See the
[performance notes](performance.md) for measured startup and footprint.

Release desktop packages omit PDB files by default. Publish with
`-p:TestraPublishSymbols=true` to include native and managed debug symbols.

## Prepare release candidates

The build workflow also uploads a separate release artifact per platform. Each contains a native desktop installer, desktop and CLI
archives and a shared SHA-256 manifest. Each archive includes the license, security policy, examples, loopback sample server and offline user, CLI, operations, migration and Test Studio guides. Open `Testra/docs/user-guide.md` after extraction. The archives are
unsigned. No workflow publishes a GitHub release.

For a local candidate, publish the self-contained desktop and CLI into `dist/desktop` and `dist/cli`
for the same runtime. Run the packaged CLI check, then create the archives. Use Python 3.12 and run on the target OS with Inno Setup 6 on Windows, dpkg-deb on Linux or codesign and hdiutil on macOS. Omit `--installer` for archives only. Before a new release, update the installer version in `scripts/package-release.py` and check that it matches the application version.

```powershell
dotnet publish src/Testra.App.Avalonia -c Release -r win-x64 --self-contained true -o dist/desktop
dotnet publish src/Testra.Cli -c Release -r win-x64 --self-contained true -o dist/cli
python scripts/test-packaged-cli.py dist/cli/Testra.Cli.exe
python scripts/package-release.py win-x64 dist artifacts/packages --installer
Get-FileHash artifacts/packages/*.zip,artifacts/packages/*.exe -Algorithm SHA256
```

Compare each digest with the matching manifest, extract into an empty directory and follow the
[migration pilot](migration.md) before distributing a candidate. Repeat on each target OS.
Follow the [release checklist](release-checklist.md) before publication.
