# Release checklist

Use a fresh copy per candidate. Record the proposed version, full commit SHA, workflow run, owner, date and links to evidence. Leave unverified items open. Hold publication for failed checks, data loss, exposed credentials or unexplained regressions.

## Freeze and build

- [ ] Review the diff, [change log](../CHANGELOG.md), upgrade notes, [user guide](user-guide.md) and bundled examples. Check screenshots and logs for private data.
- [ ] Review dependency advisories and redistribution licenses. Resolve or explicitly document any accepted risks.
- [ ] Run the [build workflow](https://github.com/koznak/Testra/actions/workflows/build.yml) manually for the exact commit if a matching PR run is unavailable. Check Release tests, packaged CLI results and artifact names. Record SDK and OS versions.
- [ ] Follow [packaging](packaging.md) in clean output directories. Check archive contents for accidental local databases, key files and test outputs. Verify digests before extraction.

## Exercise each target

Record pass, failure or blocker with evidence for every cell. Windows CI includes startup smoke tests. Interactive checks require a desktop session.

| Target | Extract and launch | Local exercise and retry | CLI suite and JUnit | Upgrade and rollback |
| --- | --- | --- | --- | --- |
| win-x64 | Pending | Pending | Pending | Pending |
| linux-x64 | Pending | Pending | Pending | Pending |
| osx-arm64 | Pending | Pending | Pending | Pending |

- [ ] Start with a clean isolated data home. Complete the [local exercise](user-guide.md#your-first-test) without a model and [run the CLI samples](cli.md#run-a-local-test). Confirm 201, deliberate 422, successful retry and passing XML. Check a failed assertion returns a nonzero exit.
- [ ] Open a disposable copy of an older workspace. Check restored tabs, environments, collections, history and protected values. Rehearse [rollback](operations.md#back-up-and-restore).
- [ ] Check keyboard navigation, display scaling, both themes and long responses. Run the [migration pilot](migration.md) against approved test endpoints.
- [ ] With synthetic data, check a local and an approved hosted model, invalid credentials, cancellation, streaming where supported, policy restrictions and approval prompts. Inspect exports for unintended secrets.
- [ ] Repeat the [benchmarks](performance.md) on comparable hardware and record any changes to launch time, memory and package size.

## Publish and recover

- [ ] Record the signing decision. For signed distribution, sign applicable binaries and complete platform verification including macOS notarization as required. Repackage, regenerate SHA-256 manifests and retest the final bytes. Clearly label unsigned previews.
- [ ] Obtain release-owner approval. Tag the tested commit, attach verified archives and manifests, list supported targets, known limitations, signing status and backup steps. Check download integrity from a clean machine. CI leaves publication to the maintainer.
- [ ] Keep the previous version and manifests available. If a regression is confirmed, pause distribution, identify affected builds and publish recovery instructions. Preserve the affected workspace and restore the matching pre-upgrade backup before downgrading. Use [private reporting](../SECURITY.md) for suspected vulnerabilities.
