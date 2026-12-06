# Packaging Testra (Windows)

The WinUI app is configured as **unpackaged** (`WindowsPackageType=None`) for fast local runs.

## Unpackaged run

```powershell
dotnet run --project src/Testra.App.WinUI/Testra.App.WinUI.csproj -c Debug -p:Platform=x64
```

## Self-contained publish (x64)

```powershell
dotnet publish src/Testra.App.WinUI/Testra.App.WinUI.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
```

## MSIX (optional)

1. Set `<WindowsPackageType>MSIX</WindowsPackageType>` in `Testra.App.WinUI.csproj`.
2. Create a signing certificate for sideloading.
3. Build / package from Visual Studio (**Publish → Create App Packages**) or:

```powershell
msbuild src/Testra.App.WinUI/Testra.App.WinUI.csproj /p:Configuration=Release /p:Platform=x64 /p:GenerateAppxPackageOnBuild=true
```

`Package.appxmanifest` is already present for MSIX identity and capabilities (`internetClient`, `runFullTrust`).
