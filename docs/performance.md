# Performance measurements

Use a Release build and PowerShell 7. The desktop harness runs each launch in a new
output directory with an isolated workspace. It records process samples and startup
milestones without opening the default Testra database.

```powershell
dotnet build src/Testra.App.Avalonia -c Release
./scripts/Measure-Desktop.ps1 -Runs 3 -IdleSeconds 5
dotnet run --project scripts/PerformanceFixture -c Release -- artifacts/workspace-fixture
./scripts/Measure-Desktop.ps1 -Fixture artifacts/workspace-fixture -Runs 3 -IdleSeconds 5
```

Pass `-Executable` to benchmark a published desktop binary. The synthetic fixture has
2,000 requests in 20 folders, 1,000 history entries and 20 saved tabs. The fixture is
created locally because the workbench session uses platform-protected data.

A first launch uses a new workspace or an untouched copy of the fixture. A repeat
launch reuses that workspace after a close. These labels describe app and workspace
state. Operating-system disk caches can remain warm in both cases.

The report contains the Git revision and dirty state, executable hash, platform,
startup milestones from app entry, wall-clock ready time including process launch,
sampled startup peak memory, and an idle-window CPU and memory sample. Working set
includes resident shared pages. Private bytes track private committed process memory.
Compare both on the same machine with the same configuration. The harness samples
approximately every 40 ms plus process-counter and trace-read overhead, so short
memory spikes can be missed.

For manual traces, set `TESTRA_STARTUP_TRACE` to a writable file path. Set
`TESTRA_DATA_HOME` to an isolated directory when an experiment should use its own
database, sessions, and keys. Normal startup uses the default data directory when
this override is absent.

## Windows desktop benchmark, 16 December 2026

Revision [e280b79](https://github.com/koznak/Testra/commit/e280b798ac3aaf9235e84d0148f7e517f360f159), framework-dependent Release, default software rendering, Windows x64 build 26300, 20 logical processors. Download the [fresh samples](performance/e280b79-fresh.json) and [seeded samples](performance/e280b79-seeded.json) for individual timings, process metrics, startup traces and executable digest.

Each row summarizes five launches. Values are medians with the full range for wall time to the application's ready signal. Private memory and working set are separate measurements in MiB. CPU is process time during roughly five idle seconds.

| Workspace | Launch | Ready seconds (range) | Idle private | Idle working set | Sampled startup peak working set | Idle CPU ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Fresh | First | 2.84 (2.73–6.78) | 76.2 | 169.7 | 177.1 | 93.8 |
| Fresh | Repeat | 2.88 (2.73–5.54) | 75.9 | 168.5 | 174.4 | 109.4 |
| Seeded | First | 3.39 (3.21–3.77) | 96.6 | 191.1 | 198.6 | 125.0 |
| Seeded | Repeat | 3.50 (3.27–3.56) | 96.1 | 190.9 | 190.1 | 125.0 |

Each pair starts in a new directory, empty or copied from a fixture containing 2,000 requests, 20 folders, 1,000 history entries and 20 tabs. Repeat uses the same workspace. The OS may cache files. Sampling stops at ready for the startup peak, so idle memory can exceed it. Two first launches on fresh workspaces took over six seconds. All samples are included. These measurements describe one machine under variable load. They do not establish a cross-platform guarantee or a current comparison with another client.

### Reproduce the measurement

Use the updated fixture utility in this checkout with the .NET 10 SDK and new output paths. The verification command exercises workspace restoration. Use a separate copy for verification to preserve the original fixture.

```powershell
dotnet publish src/Testra.App.Avalonia -c Release --self-contained false -o artifacts/measure/desktop
dotnet run --project scripts/PerformanceFixture -c Release -- artifacts/measure/fixture
Copy-Item artifacts/measure/fixture artifacts/measure/check -Recurse
dotnet run --project scripts/PerformanceFixture -c Release -- --verify-restore artifacts/measure/check
./scripts/Measure-Desktop.ps1 -Executable artifacts/measure/desktop/Testra.exe -Runs 5 -IdleSeconds 5 -OutputDirectory artifacts/measure/fresh
./scripts/Measure-Desktop.ps1 -Executable artifacts/measure/desktop/Testra.exe -Runs 5 -IdleSeconds 5 -Fixture artifacts/measure/fixture -OutputDirectory artifacts/measure/seeded
```

The sections below preserve earlier experiments. Compare results only when the launch signal, workspace, build type and idle interval match.

## Baseline on master

These are medians of three runs on the same Windows x64 machine, with three
seconds between ready and the idle memory reading. The baseline used master at
`dfbdf53` plus the trace and harness changes. No Postman comparison was performed.

| Workspace | Launch | Wall ready | Idle private | Idle working set |
| --- | --- | ---: | ---: | ---: |
| Fresh | First | 2.40 s | 185 MiB | 213 MiB |
| Fresh | Repeat | 2.53 s | 185 MiB | 216 MiB |
| Seeded | First | 8.70 s | 751 MiB | 779 MiB |
| Seeded | Repeat | 8.35 s | 747 MiB | 778 MiB |

The seeded trace recorded a long gap after the collection tree was published and
before the environment query resumed. The milestone boundaries include dispatcher
work, so the gap does not identify SQL latency on its own. The trace and memory
samples make collection rendering a priority for the long-session milestone.

Raw measurements are available for the [fresh](performance/baseline-fresh.json)
and [seeded](performance/baseline-seeded.json) workspaces.

## Startup optimization

History loads when the drawer opens. Saved tabs restore in place, with the active
request loaded at startup and the other saved requests materialized on selection.
Unsaved drafts remain available from the protected workbench session.

To check this behavior against the seeded workspace:

```powershell
dotnet run --project scripts/PerformanceFixture -c Release -- --verify-restore artifacts/workspace-fixture
```

## Response memory

The full retained response stays available to Copy, Compare and tools that need
the original payload. The active tab builds the selected preview on demand.
Switching views or leaving a tab releases its derived response preview and JSON
tree. The HTTP reader rents a bounded transfer buffer, clears it on return, and
uses a modest known content length to avoid growing the destination buffer in
steps. The configured body ceiling is preserved.

## Large workspace results

After deferring tab/history work, releasing inactive response previews, and
virtualizing collection rows, the same three-run workload produced these
medians on the baseline machine:

| Workspace | Launch | Wall ready before → after | Idle working set before → after |
| --- | --- | ---: | ---: |
| Fresh | First | 2.40 → 2.20 s | 213 → 213 MiB |
| Fresh | Repeat | 2.53 → 2.33 s | 216 → 212 MiB |
| Seeded | First | 8.70 → 2.58 s | 779 → 232 MiB |
| Seeded | Repeat | 8.35 → 2.47 s | 778 → 231 MiB |

The seeded first-launch working set fell about 70%. Fresh startup results
are close enough that the three-run sample does not establish a smaller idle
memory footprint for empty workspaces. These numbers cover startup and the
post-ready sampling window, rather than sustained response or suite workloads.

The collection list keeps the full hierarchy for search and navigation, and
realizes rows in the viewport. History pages project metadata in SQLite, with
full request snapshots loaded only for replay. Closed request tabs cancel any
in-flight send and release the history refresh handler.

Raw after measurements are available for the [fresh](performance/optimized-fresh.json)
and [seeded](performance/optimized-seeded.json) workspaces.

## Windows package footprint

Uncompressed publish directory size, Windows x64:

| Package | With symbols | Default Release |
| --- | ---: | ---: |
| Self-contained | 217.46 MiB | 117.12 MiB |
| Framework-dependent | 141.25 MiB | 40.90 MiB |

The smaller packages omit PDB files. Both Windows desktop packages reached a ready
workspace on first and repeat launch. Both CLI package variants completed the same
36-step loopback suite with captures, a JSON contract check, and JUnit output.
The cross-platform CI configuration is checked in for future runs. Trimming is
outside the measured package comparison.

## Contextual desktop comparison

Windows x64, framework-dependent Release builds of `87db615` and the desktop code in
`758a688`. The panel was closed. Each figure is the median of three launches per case
using `Measure-Desktop.ps1` with three idle seconds. The seeded fixture used 2,000 requests
and 20 restored tabs. The new default opens Home. The original build opens its earlier
default view. The probe separately checks that switching to the client loads the editor
and preserves response search and the split layout.

| Workspace | Launch | Ready, original → new | Private MiB | Working set MiB |
| --- | --- | ---: | ---: | ---: |
| Fresh | First | 5.65 → 3.10 s | 185.5 → 205.8 | 211.9 → 215.5 |
| Fresh | Repeat | 5.52 → 2.86 s | 185.9 → 201.0 | 214.5 → 211.5 |
| Seeded | First | 2.36 → 3.68 s | 205.2 → 199.4 | 230.2 → 229.3 |
| Seeded | Repeat | 2.86 → 3.42 s | 205.3 → 203.1 | 230.3 → 233.0 |

These runs were sequential and machine load varied. Other development work overlapped
some measurements. An earlier five-run original-build sample with five idle seconds
measured 1.96 s fresh and 2.34 s seeded on first launch. Timing needs a controlled
interleaved retest before drawing conclusions about speed. Idle working set stayed within
2% across these cases. Private memory in fresh workspaces increased by 15–20 MiB even
after deferring the scenario and request editors. That increase remains open for profiling.

## Windows rendering and startup follow-up

Compared the previous desktop executable from `758a688` with `372687d` on Windows
x64 using the same Release publish mode and fixture. Each row shows medians of three
launches with two idle seconds. Copilot was closed. The seeded fixture contains
2,000 requests and 20 restored tabs.

| Workspace | Launch | Ready seconds | Private MiB | Working set MiB |
| --- | --- | ---: | ---: | ---: |
| Fresh | First | 2.98 → 2.27 | 203.2 → 76.4 | 215.6 → 174.0 |
| Fresh | Repeat | 4.10 → 2.06 | 201.1 → 75.9 | 211.7 → 172.6 |
| Seeded | First | 3.57 → 2.69 | 199.0 → 96.5 | 229.4 → 195.3 |
| Seeded | Repeat | 3.50 → 2.52 | 204.1 → 96.9 | 233.8 → 195.4 |

Storage and UI initialization now overlap. Windows defaults to software rendering.
An automatic-renderer trial with early storage initialization still used about
202 MiB private on a fresh launch. Software rendering can cost more CPU when
redrawing large windows. Set `TESTRA_RENDERER=auto` to compare on the target
device. Later loopback checks measured median large-response tab switching around
39 ms across five switches. The runs were sequential with variable load and some
overlapping test work. Treat timings as directional. Startup measurements precede
Test Studio and do not measure the cost of an open Studio window.

## Historical comparison with Postman

On 10 December 2026 a Release build of Testra (`698fdd5`) and Postman 12.31.6 were cold-started three times each on a Dell XPS 15 9530 (13th Gen Core i9-13900H, 64 GB). The bars are the median. The mark on each bar is the lowest and highest run.

![Cold start and idle memory for Testra and Postman 12.31.6](images/postman-comparison.png)

Testra's window was ready in **3.0 seconds** (2.7–3.5) and was using **212 MB** (207–219) fifteen seconds later. Postman's workspace window was ready in **10.5 seconds** (8.4–12.7) and was using **1,049 MB** (1,047–1,053).

The clock starts at process launch and stops when the main window is visible and showing a workspace. Postman is the whole process tree (five processes on these runs). Testra is the one `Testra.exe`. Memory is the sum of working sets. Opening ten more blank request tabs in Testra, on top of the scratch tab it opens at launch, brought the working set to **242 MB** (238–245). Postman's new-request control could not be driven repeatably on this workspace, so that step is left off the chart.

Testra loaded its local database (`testra.db`, 120 KB). Postman loaded the existing local profile. The workspace store is about 380 KB, inside a 111 MB roaming profile that also holds Chromium cache. The numbers are from this PC on this date, and they cover start time and memory only.
