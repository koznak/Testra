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
Linux, and macOS. It runs the packaged CLI with `--help` and uploads the publish
directories for each target. These builds can be downloaded from the workflow run.

Distribution signing and installer packaging require platform signing credentials
and a release configuration. The workflow produces unsigned build artifacts.
