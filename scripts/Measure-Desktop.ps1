#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $Executable = "$PSScriptRoot/../src/Testra.App.Avalonia/bin/Release/net10.0/Testra.exe",
    [ValidateRange(1,30)] [int] $Runs = 3,
    [ValidateRange(1,60)] [int] $IdleSeconds = 5,
    [ValidateRange(3,120)] [int] $StartupTimeoutSeconds = 30,
    [string] $Fixture,
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$Executable = (Resolve-Path -LiteralPath $Executable).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $PSScriptRoot "../artifacts/performance-$([guid]::NewGuid().ToString('N'))"
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory.' }
if ($Fixture) {
    $Fixture = (Resolve-Path -LiteralPath $Fixture).Path
    $relativeOutput = [IO.Path]::GetRelativePath($Fixture, $OutputDirectory)
    if (-not [IO.Path]::IsPathRooted($relativeOutput) -and
        $relativeOutput -ne '..' -and -not $relativeOutput.StartsWith("..$([IO.Path]::DirectorySeparatorChar)")) {
        throw 'Choose an output directory outside the fixture.'
    }
}

New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$commit = git -C $PSScriptRoot rev-parse HEAD
$dirty = [bool](git -C $PSScriptRoot status --porcelain)
$results = [Collections.Generic.List[object]]::new()
foreach ($run in 1..$Runs) {
    $runDirectory = Join-Path $OutputDirectory "run-$run"
    $data = Join-Path $runDirectory 'workspace'
    New-Item -ItemType Directory -Path $data -Force | Out-Null
    if ($Fixture) {
        Get-ChildItem -LiteralPath $Fixture -Force |
            Copy-Item -Destination $data -Recurse
    }

    foreach ($launch in @('first-launch', 'repeat-launch')) {
        $trace = Join-Path $runDirectory "$launch.jsonl"
        $info = [Diagnostics.ProcessStartInfo]::new($Executable)
        $info.UseShellExecute = $false
        $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
        $info.Environment['TESTRA_DATA_HOME'] = $data
        $info.Environment['TESTRA_STARTUP_TRACE'] = $trace
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $app = [Diagnostics.Process]::Start($info)
        try {
            $ready = $false
            $peakPrivate = 0L
            $peakWorkingSet = 0L
            while ($timer.Elapsed.TotalSeconds -lt $StartupTimeoutSeconds -and -not $app.HasExited) {
                $app.Refresh()
                $peakPrivate = [Math]::Max($peakPrivate, $app.PrivateMemorySize64)
                $peakWorkingSet = [Math]::Max($peakWorkingSet, $app.WorkingSet64)
                if ((Test-Path -LiteralPath $trace) -and
                    (Select-String -LiteralPath $trace -SimpleMatch '"stage":"workspace-ready"' -Quiet)) {
                    $ready = $true
                    break
                }
                Start-Sleep -Milliseconds 40
            }
            if (-not $ready) { throw "Testra did not reach workspace-ready. Inspect $runDirectory." }
            $wallReady = $timer.Elapsed.TotalMilliseconds
            $app.Refresh()
            $cpuBefore = $app.TotalProcessorTime.TotalMilliseconds
            $idle = [Diagnostics.Stopwatch]::StartNew()
            Start-Sleep -Seconds $IdleSeconds
            $app.Refresh()
            $results.Add([pscustomobject]@{
                run = $run; launch = $launch; wallReadyMs = $wallReady
                idlePrivateBytes = $app.PrivateMemorySize64
                idleWorkingSetBytes = $app.WorkingSet64
                sampledStartupPeakPrivateBytes = $peakPrivate
                sampledStartupPeakWorkingSetBytes = $peakWorkingSet
                idleCpuMs = $app.TotalProcessorTime.TotalMilliseconds - $cpuBefore
                idleSampleMs = $idle.Elapsed.TotalMilliseconds
                trace = @(Get-Content -LiteralPath $trace | ForEach-Object { $_ | ConvertFrom-Json })
            })
        }
        finally {
            if (-not $app.HasExited) {
                if (-not $app.CloseMainWindow() -or -not $app.WaitForExit(5000)) {
                    $app.Kill()
                    $app.WaitForExit()
                }
            }
            $app.Dispose()
        }
    }
}

$report = [pscustomobject]@{
    revision = $commit; instrumentationWorkingTreeDirty = $dirty
    executableSha256 = (Get-FileHash -LiteralPath $Executable).Hash
    machine = [Runtime.InteropServices.RuntimeInformation]::OSDescription
    architecture = [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString()
    logicalProcessors = [Environment]::ProcessorCount
    fixture = if ($Fixture) { Split-Path $Fixture -Leaf } else { 'fresh' }
    samples = $results
}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'results.json')
$results | Format-Table run, launch, wallReadyMs, idlePrivateBytes, idleWorkingSetBytes, idleCpuMs
Write-Output "Raw measurements: $OutputDirectory"
