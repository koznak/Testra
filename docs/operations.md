# Workspace operations and privacy

See the [user guide](user-guide.md) for model setup and the [CLI guide](cli.md) for automation. Set process environment variables before launching Testra and restart after changing them.

## Back up and restore

Testra uses the operating system's .NET `LocalApplicationData` directory with a `Testra` subfolder. On Windows this is normally `%LOCALAPPDATA%\Testra`. Set `TESTRA_DATA_HOME` to an absolute path to isolate a workspace. The CLI option `--database` selects the database file. Use an isolated data home as well when testing upgrades.

1. Close all desktop and CLI processes using the workspace. Copy the entire data folder, including `testra.db`, any SQLite sidecar files, session, model profiles, protected history, pins and `secrets.key`. Separately back up saved scenarios, suite directories and OAuth configuration outside that folder.
2. Restrict access to the backup and encrypt it using your organization's backup system. The database and exports can contain plain text. Windows normally uses current-user DPAPI for protected values. Other platforms and the fallback path use a local key file. A copy may be unusable under a different OS account. Anyone with both key and data may be able to read protected content.
3. Restore a copy to a new directory under the original account. Point `TESTRA_DATA_HOME` there for a test launch. Confirm collections, environments and protected settings load. Do not send production requests to test a restore.
4. Database initialization can upgrade older schemas to version 3. For rollback, close the new version, preserve its data separately, and reopen the pre-upgrade backup with its matching build. Older builds may reject newer schemas.

## Privacy and managed runs

Testra stores workspace data in local SQLite and protects saved Auth credentials and desktop
session drafts. New history entries omit query strings, headers, bodies, and Auth values.
Older history entries can still contain request data. Postman and scenario files can contain
literal values entered in URLs, custom headers, or bodies, so review them before sharing.

API calls go to the selected destinations. **Draft** previews the model, endpoint and exact
prompt text. Check for sensitive information before selecting **Send to model**. Testra masks
common credential patterns and literal URL query values, but pasted text can still contain
secrets. You can exclude environment names in the dialog or set `TESTRA_AI_VARIABLE_NAMES=0`
before startup. Stored variable values and response bodies are excluded from automatic context.
The preview also offers separate, default-off choices for the active request method and path
(without query or fragment), documented status codes, sampled top-level schema fields, and the last response status and sampled
JSON field names and types. Inspect paths and property names for identifiers before sharing.
Values, headers and raw bodies are excluded from these attachments. Large, truncated or invalid
responses contribute only their status and an omission notice.

Use the final model endpoint directly because provider redirects are disabled. Cancelled,
invalid or oversized drafts leave the existing plan intact. Review valid drafts before running.

Set `TESTRA_SCENARIO_ALLOWED_HOSTS` to a comma-separated list of exact scenario destinations.
Set `TESTRA_SCENARIO_CONFIRM_HOSTS` to require approval before sending to selected hosts.
Managed scenario requests stop at redirects and validate TLS certificates for HTTPS.
The desktop prompts with the resolved origin. For CI, use `--confirm-host`.

### Data to review before sharing

Raw comparison snapshots, exported scenarios, custom headers, test expectations and local logs can expose data. Treat exports as sensitive until reviewed. SQL storage is local and does not imply full-database encryption. Turning off chat history removes its saved conversation file. Removing a model profile, clearing API history and deleting pinned runs are separate actions. Avoid placing secrets in URL paths, prompts, collection names or test titles.

## Workspace AI policy

`TESTRA_AI_WORKSPACE_POLICY` accepts JSON keyed by workspace ID. For example, replace
the example ID below with your own before starting the desktop or CLI.

```json
{"11111111-1111-1111-1111-111111111111":{"enabled":true,"allowEdits":false,"allowGeneratedWrites":false,"modelOrigins":"http://localhost:11434"}}
```

This limits model sharing to local Ollama, disables Copilot edits and blocks marked AI steps
using methods other than GET, HEAD and OPTIONS in that workspace. Global origin restrictions
still apply. Invalid policy JSON disables workspace AI operations. The connection test in
Settings uses the global provider restriction and sends a fixed ping without workspace data.
Existing unmarked files, manual requests and trusted user changes remain under user control.

## Running AI drafts

Newly drafted steps carry a `requiresApproval` flag through saving, editing and reopening.
Testra asks before each flagged step, after resolving variables. The desktop shows the method,
origin and environment. Redirects and Host overrides are disabled for those steps.
For CLI runs, review the file first and pass `--approve-origin https://staging.example.com`
for each approved origin, including a non-default port. This authorizes all flagged steps at
that origin for this invocation. The host allowlist still applies. Older files lack this marker.
Treat all files as untrusted because anyone editing a file can remove the flag.

## Runtime controls

| Variable | Purpose |
| --- | --- |
| `TESTRA_AI_ALLOWED_ORIGINS` | Limit model requests to comma-separated origins, including port where applicable. Omit paths. Example `http://localhost:11434`. |
| `TESTRA_AI_ASSISTANT=0` | Hide Copilot. Other model actions have separate controls. |
| `TESTRA_AI_VARIABLE_NAMES=0` | Omit environment variable names from automatic scenario drafting context. Review manually entered text separately. |
| `TESTRA_RENDERER=auto` | Restore platform renderer selection on Windows if software rendering affects redraws. |
| `TESTRA_STARTUP_TRACE` | Write optional startup stage timings to a specified file. Leave unset for ordinary use. |

For controlled deployments, start with a separate test workspace, synthetic credentials and allowed staging hosts. Review the resolved origin before approving each generated write. Restrict network egress independently. Host controls for scenario execution do not restrict ordinary interactive sends.

### OAuth profiles

Set `TESTRA_OAUTH_PROFILES` to the path of a local JSON file, or place `oauth-profiles.json` beside the default workspace database.

```json
{
  "profiles": {
    "staging": {
      "grant": "authorization_code",
      "clientId": "testra-desktop",
      "authorizationEndpoint": "https://login.example.test/authorize",
      "tokenEndpoint": "https://login.example.test/token",
      "origins": ["https://api.example.test"],
      "scope": "read write"
    }
  },
  "collectionDefaults": {}
}
```

Enter the profile name in the request Auth tab (Auth type **None**) or in a scenario step. Use `-` to opt out of a collection default. Collection defaults map collection IDs to profile names. Desktop sends open the system browser when sign-in is needed. Register a loopback redirect for `http://127.0.0.1:<port>/callback/` with your provider. Tokens remain in memory for the app session.

For CI, configure the same profile name in a separate file with `"grant": "client_credentials"` and `"secretEnvironmentVariable": "TESTRA_OAUTH_CLIENT_SECRET"`. Supply the secret through the CI environment. OAuth requests validate TLS and stop at redirects.
