# Move a Postman collection to Testra

## Try a small collection

Open **Testra** from the extracted desktop package. Select **Import**, choose
[postman.json](../examples/postman.json), review the two requests and confirm.
Select no environment in a clean workspace. Right-click **Posts** and choose **Run requests…**.
The first GET captures an author ID. The next GET checks that the author's username is Bret.
The example contacts JSONPlaceholder. **Run with CSV or JSON…** and
[posts.csv](../examples/posts.csv) repeat the pair twice.

From the extracted CLI package on Windows, run

```powershell
.\Testra.Cli.exe run-collection examples/postman.json --folder Posts --data examples/posts.csv --junit results.xml
```

On Linux or macOS use `./Testra.Cli` in place of `.\Testra.Cli.exe`.
The CLI reads the Postman file directly. It uses local settings and history and does not save the collection.
Use `--environment Dev` for an existing, uniquely named local environment. Use a unique folder name.
Exit codes are 0 for success, 1 for failed checks or requests, 2 for setup errors and 130 for cancellation.
JUnit identifies steps by number and omits URLs, bodies and variable values.

## Move your own work

1. Keep your original exports. Choose Postman Collection v2.1 JSON and any environment and globals JSON files.
   Review destinations, scripts, credentials, variable references and destructive methods before running anything.
2. Select all files together in **Import**. Confirm counts, renamed copies and skipped global keys.
   Cancel leaves the database unchanged. Confirm saves the batch together. Global keys affect existing requests too.
3. Select the environment and check values in its editor. Supply credentials absent from exports.
   Auth fields and variables explicitly marked secret use local protection. Headers, URLs, ordinary variables
   and request bodies may contain plaintext. Avoid committing secrets or sharing unreviewed exports.
4. Right-click a request and select **Review imported tests**. Revealing unconverted source may display secrets.
   Collection runs stop before sending if a selected request has an unsupported script, auth type or body mode.
   Rewrite those events in the source and reimport, select a compatible folder, or recreate checks in a Testra scenario.
   Manual Send sends a single request without executing imported tests.
5. Start with a read-only folder against a test server. Compare statuses, captures and expected failures
   to your previous run before adopting the collection in CI. The runner uses saved requests.
   **Stop** cancels remaining work. Completed changes on a server cannot be rolled back by Testra.

## Compatibility

| Feature | Behavior |
| --- | --- |
| Folders | Nested folders and saved order. CLI folder names must be unique. |
| Requests | GET, POST, PUT, PATCH, DELETE, HEAD and OPTIONS. String URLs or URL objects with raw URLs, structured query fields, headers, raw and URL-encoded bodies. Check path parameters and dynamic variables manually. |
| Authentication | Basic, bearer, API key and explicit noauth. Inherited settings are copied at import. Configure OAuth separately. |
| Variables | Run captures override data rows, then CLI TESTRA_VAR_ values, environment, collection and globals. Keys are case-insensitive. Captures reset per iteration. CSV needs a header. JSON needs an array of objects. |
| Checks | Literal status, response time below a threshold and simple JSON path equality. One check per pm.test wrapper. Comparisons use Testra text semantics. Without a status check or response contract Testra expects 2xx. |
| Scripts | Direct JSON captures become run-local variables. Pre-request scripts, custom logic, library calls and unsupported test events are retained for review. No JavaScript runtime. |
| Export | Request interchange only. Keep original files for scripts, variables and full Postman metadata. |

Supported statement examples

```js
pm.test("Created", function () { pm.response.to.have.status(201); });
pm.expect(pm.response.responseTime).to.be.below(1000);
pm.expect(pm.response.json().data[0].id).to.equal(7);
pm.environment.set("userId", pm.response.json().userId);
```

## Pilot checklist

Try one small collection and one representative team collection in a disposable workspace.
Record the Testra version, OS, time to first successful request, expected and imported request counts,
converted and blocked tests, and discrepancies in status or variable resolution. Check one intentional
failure in JUnit. Report only sanitized reproductions in [GitHub issues](https://github.com/koznak/Testra/issues).
Exclude real endpoints, exported workspaces, credentials, response bodies and original scripts.
