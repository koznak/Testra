# Change log

## Unreleased

Highlights of the current development build. The release date and version are pending.

### API testing

- Start from Home with a test goal or cURL request. Review generated cases in Test Studio and save scenarios for CLI execution.
- Inspect failed checks against historical results when available and review a temporary retry.
- Import supported Postman workflows and export suites for automated runs with JUnit reporting.

### Setup and operations

- The [user guide](docs/user-guide.md) covers model profiles, hosted and local setup, request editing and troubleshooting.
- Desktop and CLI packages include the sample API, [scenario](examples/items.testra.json), [suite](examples/suite.json) and offline guides.
- The [benchmark report](docs/performance.md) includes Windows startup traces and memory samples for fresh and populated workspaces. The restore verification utility now supplies the scenario baseline service.

### Upgrade notes

[Back up the full workspace](docs/operations.md#back-up-and-restore) before first launch. Older builds can reject schema version 3. Review [migration limitations](docs/migration.md) before replacing a collection runner. CI archives are unsigned.
