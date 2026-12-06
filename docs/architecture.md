# Testra Architecture

## Overview

Testra is a lightweight API client built with Clean Architecture on .NET 10.

```
Testra.App.Avalonia  →  Testra.Application  →  Testra.Domain
                              ↑
                     Testra.Infrastructure
```

## Layers

| Project | Responsibility |
|---------|----------------|
| `Testra.Domain` | Entities, value objects, variable resolution, auth application |
| `Testra.Application` | Use cases (mediator handlers), ports, DTOs |
| `Testra.Infrastructure` | SQLite/EF Core, HttpClient executor, Postman import/export, secret protection |
| `Testra.App.Avalonia` | Avalonia desktop shell (Windows / macOS / Linux), ViewModels, theming |

## Cross-platform UI

A single Avalonia UI targets Windows, macOS, and Linux. Secrets use DPAPI on Windows and an AES key file elsewhere (`LocalSecretProtector`).

## Future ports

- Web: add `Testra.App.Web` (Blazor) against the same Application ports
- Team sync: implement `IWorkspaceSync` in Infrastructure without changing Domain

## Data

Local SQLite database under the OS app-data folder:

- Windows: `%LocalAppData%/Testra/testra.db`
- macOS / Linux: `~/.local/share/Testra/testra.db` (via `LocalApplicationData`)

Postman Collection v2.1 JSON is used for import/export only.
