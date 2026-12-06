# Testra

**A lightweight, Postman-like API client for Windows, macOS, and Linux.**

Testra focuses on the everyday HTTP workflow—build a request, organize it in collections, switch environments, and inspect the response—without the weight of a full collaboration suite. Data stays on your machine in a local SQLite database.

| | |
|---|---|
| **Platform** | Windows · macOS · Linux (Avalonia desktop) |
| **Stack** | .NET 10 · Avalonia 12 · EF Core · SQLite |
| **Architecture** | Clean Architecture (shared Domain / Application / Infrastructure) |

---

## Features

- **Request builder** — GET, POST, PUT, PATCH, DELETE, HEAD, OPTIONS with params, headers, body, and auth
- **Collections** — folders and requests with dirty/save UX
- **Environments** — named environments and `{{variable}}` substitution
- **Auth** — None, Bearer token, Basic, and API Key (header or query)
- **Response viewer** — pretty JSON, raw body, and response headers
- **History** — recent requests for quick revisit
- **Postman** — Collection v2.1 import and export
- **Privacy-first** — local SQLite persistence; secrets protected with DPAPI (Windows) or a local AES key (macOS / Linux)

### Not in v1

Scripts/tests, GraphQL, WebSockets, gRPC, mocks, API docs, and cloud sync are intentionally deferred.

---

## Quick start

**Requirements:** [.NET 10 SDK](https://dotnet.microsoft.com/download)

```powershell
git clone https://github.com/koznak/Testra.git
cd Testra
dotnet restore
dotnet build Testra.sln -c Debug
dotnet run --project src/Testra.App.Avalonia/Testra.App.Avalonia.csproj -c Debug
```

Or open `Testra.sln` in your IDE and run the `Testra.App.Avalonia` project.

See [docs/packaging.md](docs/packaging.md) for self-contained publish per OS.

---

## Tests

```powershell
dotnet test Testra.sln
```

Unit and integration coverage includes Domain, Application, and Infrastructure, plus NetArchTest layer rules.

---

## Solution layout

```
src/
  Testra.Domain/          # Entities, value objects, variable & auth logic
  Testra.Application/     # Use cases, ports, DTOs
  Testra.Infrastructure/  # SQLite, HttpClient, Postman, secrets
  Testra.App.Avalonia/    # Cross-platform Avalonia UI
tests/
  Testra.Domain.Tests/
  Testra.Application.Tests/
  Testra.Infrastructure.Tests/
docs/
  architecture.md
  packaging.md
```

Details: [docs/architecture.md](docs/architecture.md)

---

## Keyboard shortcuts

| Shortcut | Action |
|----------|--------|
| `Ctrl+Enter` | Send request |
| `Ctrl+S` | Save request |
| `Ctrl+N` | New scratch tab |

---

## Roadmap (high level)

1. Polish macOS / Linux packaging and signing  
2. Optional team sync behind an `IWorkspaceSync` port  
3. Scripts, GraphQL, and broader protocol support after the HTTP core is solid  

---

## Contributing

Issues and pull requests are welcome. Keep Domain free of UI and infrastructure dependencies; prefer small, focused changes with tests where behavior changes.

---

## License

All rights reserved unless a license file is added to this repository.
