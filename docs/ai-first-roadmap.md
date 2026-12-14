# Testra AI-first implementation roadmap

**Status** — Implementation started. See the [baseline](ai-baseline.md). Plan, based on local master at `758eb07`. Each numbered step is a candidate for one or more independently tested commits. Check a box only after its acceptance evidence is recorded. Phase numbers indicate delivery order.

## What a developer should be able to do

Open a request, generate a useful set of checks, review their sources, run them against a chosen environment, investigate a failure, and save a regression suite that runs in CI with the model disconnected. Use this journey for every release demo.

| Stage | Ship when the developer can… | Depends on |
| --- | --- | --- |
| 0 · Baseline | Reproduce today's workflows and compare performance | Current master |
| 1 · AI foundation | Draft a scenario with inspectable context and cancel safely | 0 |
| 2 · Workspace | Ask about a selected request and review proposed edits | 1 |
| 3 · Testing | Generate checks, explain a failure and replay a saved test offline | 2 |
| 4 · Workflows | Build and replay a multi-request flow with generated data | 3 |
| 5 · API intelligence | Find gaps and review repairs across a project | 4 |
| 6 · Ecosystem | Use the same capabilities from an IDE or bounded agent | 5 |

**First public AI-first candidate** follows Phase 3. Demonstrate the core journey before investing in graph editing or autonomous execution. Continue shipping the manual client throughout. Release labels here describe scope, not publication approval.

## Architecture and invariants

Keep .NET, Avalonia, SQLite and the existing project boundaries. Start in `Testra.Application/Features` and `Abstractions`, with provider and storage adapters in `Testra.Infrastructure`. Views and view models belong in `Testra.App.Avalonia`. The CLI and future MCP host call the same application handlers. Extract a dedicated AI library only if multiple hosts need a genuinely separate dependency boundary.

```text
Desktop / CLI / MCP
        -> application use case + policy
        -> selected context -> redaction -> provider -> typed proposal
        -> local validation -> preview / diff -> explicit approval
        -> existing request, scenario or collection engine -> evidence
```

- Models propose. Local code validates, computes results and enforces permissions. A provider never receives a service container, database handle, shell or unrestricted network tool.
- Keep three decisions separate. Sharing context with a model, applying an edit, and sending HTTP requests each require the corresponding permission. Never treat an imported description, response or model reply as authorization.
- Keep model traffic separate from API traffic. Resolve secret references only inside the authorized request path. Show provider, model, included fields and exclusions. Free text can contain sensitive data even after automated redaction.
- Persist portable tests independently of prompts and conversations. Preserve v1 scenarios, suite manifests, Postman migration, OAuth, environment precedence, response contracts, existing CLI behavior and JUnit output.
- No provider connection at startup, no background analysis by default, no new telemetry. Keep manual authoring, local validation, saved runs and CI usable without a model.

## Phase 0 — Establish evidence and safeguards

- [x] **0.1 · Freeze the baseline.** Record revision, SDK, runtime, machine and build mode. Run `dotnet test Testra.sln -c Release` and the [packaged CLI check](../scripts/test-packaged-cli.py). Exercise manual send, import, drafting, save/reopen, comparison and collection runs in disposable workspaces. Record failures separately from regressions.
- [x] **0.2 · Benchmark.** Follow [performance.md](performance.md) for fresh and seeded launches. Run five first/repeat pairs for each profile. Record median ready time, idle private bytes, working set and CPU. Add send-to-render and tab-switch measurements with small and large responses.
- [x] **0.3 · Build a local demo fixture.** Extend the loopback API with a create/read sequence, a missing required field, a response shape change, a deliberately wrong expectation and a large response. Include fake secret markers and untrusted instructions. Use disposable data only.
- [x] **0.4 · Define evaluation records.** Store sanitized input, expected operation, allowed evidence, forbidden fields, expected assertions, and acceptable uncertainty. Start with 30 cases covering drafting, checks, failure analysis, malformed output, privacy and cancellation. Keep a held-out subset for release reviews.
- [x] **0.5 · Define rollout controls.** Add independent settings for assistant UI, context sharing, experimental workflow editing and external tools. Defaults preserve current behavior. Document how to disable a feature and open existing files after rollback.

**Exit evidence** — A reproducible baseline report, passing legacy fixtures, a documented manual test matrix and a local evaluation command that needs no paid account. No product claims based on synthetic comparisons alone.

## Phase 1 — AI foundation

See [verification notes](ai-baseline.md#phase-1-verification). Versioned Copilot tasks use
bounded proposals and shared masking. Workspace policy restricts model origins, generated writes
and request editing. Oversized drafts can be split when groups are independent. Native adapters
beyond the OpenAI-compatible interface and Ollama preset remain optional follow-up work.

- [x] **1.1 · Introduce a provider seam.** Wrap `ILanguageModelClient.CompleteAsync` behind `IAiProvider` with request, streamed events, final result, capabilities and cancellation. Adapt the current OpenAI-compatible client first. Keep existing endpoints, protected keys and model settings working.
- [x] **1.2 · Define typed tasks.** Add versioned records for context, evidence references, task intent, proposal, proposed operation, warning and usage. Start with scenario drafting. Reject unknown operation kinds, invalid references, oversized output and incomplete plans. Never execute a truncated proposal.
- [x] **1.3 · Build scoped context.** Collect selected method, URL template, variable names, schema fragments and user-selected facts by stable IDs. Exclude secrets, cookies, literal query values, raw bodies and unrelated history by default. Summarize large JSON locally with depth, item and byte limits. Identify omissions.
- [ ] **1.4 · Add disclosure and redaction.** Apply redaction after context assembly and before transport, logging, caching or persistence. Include nested values, authorization fields, sensitive names, pasted credentials and provider errors in tests. Show the final outbound preview, permit deselection and block sharing when policy disallows it.
- [x] **1.5 · Implement orchestration.** Route explicit actions to typed handlers. Separate system instructions from untrusted content. Parse and validate the final response locally with bounded time and size. Stream text for display only. Cancel stale requests and discard late results after workspace changes.
- [ ] **1.6 · Add the policy layer.** Define read, propose, edit and execute capabilities. Bind approvals to workspace, exact proposal revision, environment, destination and request set. Recheck resolved destinations before dispatch using the existing execution policy. Invalidate approval on edits. Block unattended production writes by default.
- [ ] **1.7 · Upgrade settings.** Add named provider profiles, connection test, local endpoint preset, optional streaming, limits, timeout and per-project restrictions. Display token usage when reported. Label estimates and omit cost when pricing is unavailable. Add native provider adapters one at a time against contract tests, starting with local Ollama compatibility, then Azure OpenAI, Anthropic and Gemini as needed.
- [ ] **1.8 · Migrate existing drafting.** Route `DraftScenarioHandler` through the new services. Preserve the eight-step v1 constraint. Give users a choice to split oversized drafts or revise the goal. Keep the prior draft intact on errors. Use idempotent storage migrations and test upgrades on a copy of a pre-change database.

**Exit evidence** — Replay the same drafting fixture through a fake streaming provider and a non-streaming adapter. Test cancellation, unavailable provider, partial JSON, oversized plans, redirects and stale approvals. Record zero secret-marker disclosures and zero unauthorized sends in the fixture suite. Verify startup makes no AI calls.

## Phase 2 — Contextual desktop workspace

- [ ] **2.1 · Prototype navigation.** Preserve the existing editor, tabs, keyboard workflow and response split. Sketch Home, API Client, Workflows, Test Studio, API Intelligence, Run History and Settings. Enable destinations as their features ship. Test narrow windows and high DPI before replacing navigation.
- [x] **2.2 · Add the assistant panel.** Introduce an independent assistant view model and a lazily created right panel. Support resize, collapse, keyboard focus return and a compact overlay. Audit existing shortcuts before assigning Ctrl+K or its macOS equivalent.
- [ ] **2.3 · Show context explicitly.** Add removable chips for request, collection, schema, selected response fields and recent run. Make switching tabs visible. Pin a snapshot or reset it on navigation. Clear project-specific context on workspace changes.
- [ ] **2.4 · Deliver Ask and Suggest.** Add request explanations, API questions and draft-scenario actions. Link answers to numbered evidence and focus the corresponding field, operation or step. Show missing context, cancellation, retry and provider setup states.
- [x] **2.5 · Deliver Edit.** Render before/after changes as typed diffs. Allow per-change acceptance, reject, undo and save-as-copy. Detect concurrent changes. Apply related edits atomically. Keep Send separate from Apply.
- [x] **2.6 · Add Home and command palette.** Offer describe a goal, paste cURL, import Postman/OpenAPI, new request and recent work. Parse supported cURL locally without shell execution. Restore previous workspace by preference. Hide empty suggestions when AI is disabled.
- [ ] **2.7 · Add session controls.** Default to session-only chat. Offer opt-in bounded local history with delete/clear controls and protected sensitive content. Virtualize messages, throttle stream updates and release inactive previews. Test keyboard navigation, screen-reader names, both themes and reduced motion.

**Exit evidence** — Complete Ask → review → edit → undo using keyboard only. Switch workspace during a streamed response and verify isolation. Confirm that cancel, reject and close never send API requests. Compare closed-panel performance with Phase 0.

### Desktop verification

The Windows Release interaction probe exercises Home, cURL, model settings, prompt review
via Ctrl+Enter, evidence targets, path selection, partial apply, reject, stale changes, undo,
copy isolation, local history controls, tab-change cancellation and scenario round trips.
It renders the compact overlay at 930 logical pixels and a light-theme bitmap at 144 DPI.
The provider is a loopback fixture. Copilot displays only validated final messages.
Physical display scaling, screen readers, end-to-end keyboard-only review, live provider
quality and workspace changes during a real stream still need separate verification.
Citations reopen available request tabs. Archived citations show the saved excerpt.
Run citations focus the first failed step in the sampled run, or its first step on success.
Schema citations lead to the request and show the excerpt without selecting an individual field.
See the [desktop comparison](performance.md#contextual-desktop-comparison) for the remaining
fresh-workspace private memory increase.

## Phase 3 — AI testing and debugging

See the [automated evaluation and voluntary pilot](test-studio-pilot.md). Model suggestions
are reviewed as text. Mutations use top-level JSON properties and are marked inferred.
Documented checks use imported response contracts, including required single-value
properties. Desktop suite opening supports individual sibling files. The CLI runs suites.

Failure review traces lookups and successful captures, identifies failed checks and
compares the original run with a matching pinned or session baseline. Failure and
baseline evidence can be deselected independently. The desktop fixture exercises
201 → 422, protected pin reopening, removal and retry isolation. Historical evidence
is limited to summaries from instrumented runs. Citation IDs are validated, but the
accuracy of each model inference still needs human review. The developer pilot remains
outstanding.

- [x] **3.1 · Create a shared evidence model.** Normalize OpenAPI constraints, saved requests, comparison results, observed responses and developer rules. Tag each proposed expectation as documented, observed, developer-defined or inferred. Keep source locations and confidence explanations. An observed value alone does not establish a business rule.
- [x] **3.2 · Ship Generate Tests.** Start with status, JSON equality, response time, header and contract checks supported by the current engine. Generate deterministic schema cases locally. Ask the model for meaningful combinations and business cases. Flag unsupported checks and ambiguous expected outcomes for review.
- [x] **3.3 · Build Test Studio.** Group happy path, missing fields, types, boundaries, duplicates, contracts and performance. Show payload diffs, expected results, environment, request count and side effects. Deduplicate, select, edit and save approved cases as existing scenarios and suite manifests. Split independent cases without breaking capture dependencies.
- [x] **3.4 · Add response intelligence.** Add AI Insights and JSON selection actions for explain, assert, capture, compare, ignore path and generate data. Implement direct transformations locally. Label sampled or truncated data. Avoid retaining full responses in chat.
- [x] **3.5 · Ship Explain Failure.** Assemble failed assertions, expected versus actual values, resolved variable provenance without values, previous steps, contract errors and baseline changes. Return observed facts, possible causes, missing evidence and the smallest suggested correction. Link each claim to available evidence.
- [x] **3.6 · Add reviewed retry.** Preview corrections in a temporary draft. Require separate approval for retries that can change server state. Never weaken checks, silently accept a changed baseline or auto-repeat a write. Compare original and retried runs side by side.
- [x] **3.7 · Close the CI loop.** Save the approved suite, reopen it, run with the AI endpoint disabled, and compare desktop and CLI outcomes. Offer reviewed CI snippets using placeholder secret references. Keep prompts, model keys and raw response data out of exported files.
- [ ] **3.8 · Pilot the first release.** Ask consenting developers to complete the same small task manually and with assistance. Record time to first useful test, accepted versus edited suggestions, misdiagnoses, provider latency, cost where known and reasons for rejection. Collect sanitized feedback without background telemetry.

**Exit evidence** — The sample fixture yields a passing suite and an intentionally failing case. Explain the failure with a verifiable source, apply a reviewed correction, then reproduce the result in CI without a provider. A wrong application response must still fail. Publish an evaluation summary with sample size and known weaknesses before expanding autonomy.

## Phase 4 — Workflows and test data

- [ ] **4.1 · Design the portable format.** Introduce a separate versioned workflow document with stable node IDs, typed inputs/outputs, variable scopes, transitions, setup, teardown and execution budgets. Document conversion from v1 scenarios. Preserve originals and refuse lossy exports. Keep the v1 reader unchanged.
- [ ] **4.2 · Build validation and sequential execution.** Reuse the existing request, assertion, contract and OAuth paths. Check references, required inputs, duplicate outputs and unreachable nodes before sending. Support cancellation, per-step results, dry-run preview, CLI exit codes and JUnit.
- [ ] **4.3 · Add data and reuse.** Reuse CSV/JSON iteration support. Introduce seeded local generators for common formats and constraints. Let AI suggest field mappings. Store seed, generator version and locale. Add typed reusable subflows with explicit inputs and bounded nesting.
- [ ] **4.4 · Add control flow incrementally.** Implement conditional branches first, then delays, bounded polling, retries and loops. Enforce total time, request and iteration budgets at runtime. Require explicit opt-in for repeatable writes. Show skipped, cancelled and failed steps distinctly.
- [ ] **4.5 · Add parallel groups and cleanup.** Isolate branch variables, require explicit joins, bound concurrency and define cancellation behavior. Run only approved cleanup steps using captured fixture IDs. Report cleanup failures separately. Never imply remote changes were rolled back.
- [ ] **4.6 · Build the editor.** Ship an accessible ordered list and dependency inspector before adding a visual graph. Both edit the same document. Support drag/reorder, keyboard alternatives, inline validation, run-to-step previews, progress and inspection of captured variable names.
- [ ] **4.7 · Generate workflows from intent.** Match goals to selected operations, infer candidate dependencies from schemas and captures, explain uncertain links and ask for missing inputs. Preview destinations, branch limits and maximum request count before approval. Do not invent endpoints for a known specification.

**Exit evidence** — Run a create → read → update → verify → cleanup fixture from both hosts. Test missing inputs, invalid cycles, duplicate writes, cancellation, parallel isolation, retry exhaustion and failed cleanup. Repeating a seed reproduces inputs. Older scenarios and collection runs still pass.

## Phase 5 — API intelligence, memory and maintenance

- [ ] **5.1 · Build a local operation catalog.** Normalize specification identity, version, method, route template, operation ID, resources and schema references. Link saved requests and tests with explicit mappings. Flag ambiguous matches for review. Index incrementally on import or change.
- [ ] **5.2 · Compute coverage.** Show distinct documented operations, operations with tests, operations actually executed and those with passing checks. Display numerator, denominator, environment and run window. Count unmapped requests separately. Avoid claiming code coverage or completeness from endpoint counts.
- [ ] **5.3 · Add project knowledge.** Define opt-in `.testra/project.yaml` and `conventions.yaml` with schema version, naming rules, expected status conventions, synthetic data rules and references to suites and baselines. Provide review, reset and delete. Never store credentials or allow repository content to raise permissions.
- [ ] **5.4 · Build API Intelligence.** Show coverage gaps, dependencies, undocumented responses and missing validation. Offer grounded questions about an operation and prioritized test suggestions. Keep retrieval scoped to the current project. Consider optional semantic indexing only if measured retrieval quality warrants its resource cost.
- [ ] **5.5 · Compare specification versions.** Detect required-field changes, removed operations, type changes and response differences locally. Map them to affected saved requests, assertions and captures. Ask AI to explain likely impact and propose regression cases.
- [ ] **5.6 · Review repairs.** Distinguish possible product regressions from outdated tests. Show old and new paths, evidence, affected tests and a per-file diff. Require explicit review for expectation changes. Preserve originals, rerun selected fixtures and support undo. Never optimize for pass rate alone.
- [ ] **5.7 · Generate documentation.** Produce Markdown guides, labeled examples, code snippets, error catalogs and draft OpenAPI descriptions from selected sources. Distinguish documented from inferred behavior. Validate generated files, redact examples and preview diffs before writing.

**Exit evidence** — Compare two known API versions with predetermined coverage and affected tests. Verify the exact counts, reject an incorrect repair, accept and undo a valid one, and confirm project context cannot leak across workspaces. Regenerate documentation without exposing fixture secrets.

## Phase 6 — MCP, IDE integration and controlled agents

- [ ] **6.1 · Define a shared tool registry.** Give each operation a stable name, versioned input/output schema, cost class, required capability, cancellation path and audit event. Enforce the same policies in desktop, CLI and MCP. Add no general-purpose command execution.
- [ ] **6.2 · Ship a read-only local MCP host.** Use an explicitly launched stdio process with a selected project root. Expose sanitized collection summaries, operation lookup, suite listing and redacted results. Bound result size. Test malformed input, workspace isolation and simultaneous desktop access.
- [ ] **6.3 · Add proposal tools.** Permit creation of reviewable draft tests, workflows and documentation. Return a stable proposal ID and diff. Require approval in a trusted Testra surface before applying changes. A model-supplied approval flag has no authority.
- [ ] **6.4 · Add controlled execution.** Allow previously approved suites in designated environments. Bind authorization to suite revision, workspace, resolved destination, permitted methods, budgets and expiry. Deny missing, stale or broadened permissions. Return redacted structured results.
- [ ] **6.5 · Introduce Agent mode.** Implement plan → validate → review → execute → observe → summarize as a bounded state machine. Add stop, step count, cost ceiling, elapsed time, request limits and a local activity log. Pause for new approval on material changes. Never silently resume interrupted writes.
- [ ] **6.6 · Validate IDE workflows.** Verify current client configuration against official documentation at implementation time. Start with one MCP client, then test a second independent client. Document installation, sample prompts, permissions, disabled-provider behavior and removal. Add native extensions only for remaining usability gaps.
- [ ] **6.7 · Prepare distribution.** Run the [packaging matrix](packaging.md), verify archive contents and checksums, smoke-test clean install and upgrade on Windows, macOS and Linux, and document signing status. Publish compatibility, AI data-flow and rollback notes with the candidate. Keep publication separate from local preparation.

**Exit evidence** — An IDE can inspect a selected project, propose a test and obtain an approved run result. Tests demonstrate denial of unapproved sends, changed destinations, expired grants, excessive budgets and cross-project reads. Stop prevents subsequent operations. The manual client remains usable with the MCP process closed.

## Quality gates and release decisions

These are proposed starting thresholds. Calibrate them against Phase 0 evidence and record changes explicitly.

| Area | Check before advancing |
| --- | --- |
| Correctness | Legacy and new automated tests pass. Desktop and CLI agree for the same approved inputs. An intentional failure remains visible in JUnit. |
| AI quality | Use deterministic fake-provider tests in CI. Separately evaluate consented live providers with sanitized fixtures. Report valid proposals, correct checks, evidence-backed diagnoses, abstentions and edit rate per provider. Target at least 90% usable proposals on supported held-out tasks before recommending a model. |
| Permissions | Zero unauthorized tool calls, secret-marker disclosures or automatic assertion weakening in the test matrix. Fail closed on malformed proposals. |
| Performance | With AI unused, investigate a median ready-time or idle private-memory increase above 5% on either baseline profile. Repeat noisy measurements. Verify zero idle provider calls and no sustained growth after repeated open/cancel/close cycles. |
| Usability | Complete the main journey by keyboard and with a narrow window. Preserve unsaved edits on cancellation or provider failure. Verify provider-free startup and clear error recovery. |
| Portability | Exercise v1 scenario, suite, Postman, OpenAPI and existing workspace fixtures. Test export/reopen and upgrade/rollback on copies. |
| Release | Record revision, test commands, fixture results, OS coverage, known limitations, disabled features and rollback steps. Do not claim untested platforms or provider support. |

### Implementation rhythm

1. Pick the next unchecked step. Identify the user-visible behavior, existing extension points and test fixture.
2. Add a failing test or reproducible manual case. Implement the smallest end-to-end change behind the relevant rollout control.
3. Run focused tests, then the solution suite and affected smoke checks. Use loopback services for automated runs. Measure performance for startup, UI, persistence or context changes.
4. Update the user guide and this checklist with evidence. Commit the tested change locally. Keep unrelated edits separate.
5. At each exit gate, demonstrate the developer journey and document gaps. Disable incomplete features independently. Keep the last working workflow available during rollout.

### First five commits to schedule

| Order | Proposed commit | Observable proof |
| --- | --- | --- |
| 1 | Record AI-first baseline and legacy compatibility cases | Fresh and seeded measurements plus regression checklist |
| 2 | Add loopback failure fixtures and sanitized AI evaluation cases | Repeatable evidence and intentional failures without external services |
| 3 | Add deterministic provider doubles and evaluation runner | CI covers streaming, invalid output and cancellation without keys |
| 4 | Add rollout settings and provider adapter around current drafting | Existing configured endpoint still drafts a v1 scenario |
| 5 | Validate typed proposals and preview redacted context | Invalid plans cannot run and fake secrets never reach the provider |

**Deferred until supported by evidence** — A framework rewrite, bundled model, mandatory vector database, always-on background agents and fully autonomous production changes are outside this roadmap. Corporate network diagnostics remain a separate workstream.
