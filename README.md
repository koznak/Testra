# Testra

Lightweight, Postman-like API testing client for Windows.

**Stack:** .NET 10 · WinUI 3 · Clean Architecture · SQLite · System.Text.Json

## Features (v1)

- HTTP request builder (GET/POST/PUT/PATCH/DELETE/HEAD/OPTIONS)
- Collections, folders, and requests
- Environments and `{{variables}}`
- Auth: None, Bearer, Basic, API Key
- Response viewer (pretty JSON, raw, headers)
- Request history
- Postman Collection v2.1 import / export
- Local-only SQLite persistence

## Run

```powershell
dotnet restore
dotnet build Testra.sln -c Debug -p:Platform=x64
dotnet run --project src/Testra.App.WinUI/Testra.App.WinUI.csproj -c Debug -p:Platform=x64
```

Requires Windows 10 1809+ and the [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) runtime.

## Test

```powershell
dotnet test Testra.sln
```

## Solution layout

```
src/
  Testra.Domain/
  Testra.Application/
  Testra.Infrastructure/
  Testra.App.WinUI/
tests/
  Testra.Domain.Tests/
  Testra.Application.Tests/
  Testra.Infrastructure.Tests/
```

## Shortcuts

| Shortcut | Action |
|----------|--------|
| Ctrl+Enter | Send request |
| Ctrl+S | Save request |
| Ctrl+N | New scratch tab |
