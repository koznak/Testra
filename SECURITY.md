# Reporting a security concern

Check [GitHub Security](https://github.com/koznak/Testra/security) for a private reporting option. If **Report a vulnerability** is available, use it. Otherwise request a private contact channel from the maintainer without disclosing the issue publicly.

Include the commit or build, OS, affected feature, impact, prerequisites and a minimal reproduction using synthetic data. Omit credentials, customer information, raw traffic, databases, key files, authentication callbacks and access tokens. If a credential was exposed, revoke it with the issuing service.

## Deployment considerations

- Review imported requests and test plans before execution. A plan can submit writes and replay earlier steps. Use a test environment with narrowly scoped credentials.
- Protect the complete local data directory and its backups. Exports, prompts, logs and response snapshots can contain sensitive content. Local secret protection does not encrypt the entire workspace.
- Inspect the model destination and prompt before sharing. Require HTTPS for remote model services and use an approved endpoint policy where appropriate.
- Verify distribution origin and checksums. Current workflow archives are unsigned. Check platform approval requirements before deployment.

See [workspace operations](docs/operations.md) for configuration and recovery.
