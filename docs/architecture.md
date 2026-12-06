# Testra Architecture

## Overview

Testra is a lightweight API client built with Clean Architecture on .NET 10.

```
Testra.App.WinUI  →  Testra.Application  →  Testra.Domain
                          ↑
                 Testra.Infrastructure
```

## Layers

| Project | Responsibility |
|---------|----------------|
| `Testra.Domain` | Entities, value objects, variable resolution, auth application |
| `Testra.Application` | Use cases (mediator handlers), ports, DTOs |
| `Testra.Infrastructure` | SQLite/EF Core, HttpClient executor, Postman import/export, DPAPI secrets |
| `Testra.App.WinUI` | WinUI 3 shell, ViewModels, theming |

## Future ports

- macOS / Linux: add `Testra.App.Avalonia` referencing Application + Infrastructure
- Web: add `Testra.App.Web` (Blazor) against the same Application ports
- Team sync: implement `IWorkspaceSync` in Infrastructure without changing Domain

## Data

Local SQLite database at `%LocalAppData%/Testra/testra.db`.

Postman Collection v2.1 JSON is used for import/export only.
