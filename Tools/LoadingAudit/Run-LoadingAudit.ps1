<#
.SYNOPSIS
    Builds a development player and runs loading tours in it, hands-free.

.DESCRIPTION
    1. -Build: checks the open Editor, builds Builds/LoadingAudit/<yyyyMMdd-HHmmss>-<commit>/EmpireAtWar.exe
       (macOS: EmpireAtWar.app) through it,
       then deletes the older builds in Builds/LoadingAudit and Builds/DevTrial. A failed build deletes nothing.
    2. Starts the newest build once per run and waits until it quits by itself. A scenario's first run on a build is an
       extra run named <scenario>_first; -Runs counts the warm runs after it.
    3. Prints the summary table of the run set (compare.py).
    Output: Logs/LoadingAudit/<RunName>/<scenario>_<first|nn>/ (transitions.csv, run.json, player.log).

.EXAMPLE
    pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Build -Scenario Small -RunName baseline
.EXAMPLE
    pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario Small -Runs 2 -FrameCap 0 -RunName baseline-uncapped

.NOTES
    Exit codes: 0 all runs done, 1 the build or a run failed (the other runs still ran), 2 blocked (nothing started).
#>
[CmdletBinding()]
param(
    [switch]$Build,
    [Parameter(Mandatory)][ValidateSet('Small', 'Worst')][string]$Scenario,
    [ValidateRange(1, 100)][int]$Runs = 5,
    [ValidateRange(1, 100)][int]$Cycles = 2,
    # Restarts of every battle through the pause menu (BattleRestart rows).
    [ValidateRange(0, 20)][int]$Restarts = 0,
    # 0 = uncapped.
    [ValidateRange(0, 1000)][int]$FrameCap = 60,
    [ValidateRange(0, 600000)][int]$SetupWaitMs = 3000,
    [ValidatePattern('^[\w.-]*$')][string]$RunName = '',
    # Start in the saved display mode instead of a 1600x900 window (launch measurements).
    [switch]$KeepDisplay,
    # Extra player arguments, split at spaces. They come first, so they win over the script's own switches.
    [string]$PlayerArgs = ''
)

$ErrorActionPreference = 'Stop'
$MIN_FREE_GB = 20
$BUILD_POLL_SECONDS = 20
$BUILD_TIMEOUT_MINUTES = 90
$MINUTES_PER_CYCLE = 4
$EXTRA_MINUTES = 3
$QUIT_GRACE_SECONDS = 30
$SHUTDOWN_LINE = 'Input System module state changed to: Shutdown.'
$DONE_LINE = '[LoadingTour] done'
$PLAYER_NAME = 'EmpireAtWar'
# Per platform: build target, build output, the program to start and the compiled game code (paths inside the build folder).
if ($IsMacOS) {
    $BUILD_TARGET = 'StandaloneOSX'
    $BUILD_OUTPUT = "$PLAYER_NAME.app"
    $PLAYER_FILE = "$BUILD_OUTPUT/Contents/MacOS/$PLAYER_NAME"
    $GAME_CODE_FILE = "$BUILD_OUTPUT/Contents/Frameworks/GameAssembly.dylib"
    $PYTHON = 'python3'
}
else {
    $BUILD_TARGET = 'StandaloneWindows64'
    $BUILD_OUTPUT = "$PLAYER_NAME.exe"
    $PLAYER_FILE = $BUILD_OUTPUT
    $GAME_CODE_FILE = 'GameAssembly.dll'
    $PYTHON = 'python'
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$buildRoot = Join-Path $root 'Builds/LoadingAudit'
$scenarioName = $Scenario.ToLowerInvariant()
$scenarioFile = Join-Path $PSScriptRoot "Scenarios/$scenarioName.json"
# The CLI picks the Editor of the project in the current folder.
Set-Location $root

function Stop-Blocked {
    param([string]$Reason)
    Write-Host "BLOCKED: $Reason" -ForegroundColor Yellow
    exit 2
}

function Invoke-Unity {
    param([string[]]$Arguments)
    $output = & unity command @Arguments --json 2>&1 | Out-String
    # scene list_open prints one JSON object per line; every other command prints one object.
    $json = $null
    try { $json = @($output | ConvertFrom-Json) }
    catch {
        try { $json = @($output -split "`r?`n" | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json }) }
        catch { $json = $null }
    }
    # An error envelope (Editor unreachable, bad parameter) has a filled "errors" list and no "status".
    if ($LASTEXITCODE -ne 0) { $json = $null }
    [pscustomobject]@{ Text = $output.Trim(); Json = $json }
}

function Assert-EditorCanBuild {
    $editor = Invoke-Unity @('editor', 'status')
    if ($null -eq $editor.Json) { Stop-Blocked "the Unity Editor of this project is not reachable: $($editor.Text)" }
    $status = $editor.Json[0]
    if ([IO.Path]::GetFullPath($status.projectPath) -ne $root) { Stop-Blocked "the Editor has another project open: $($status.projectPath)" }
    if ($status.status -ne 'ready' -or $status.compiling -or $status.domainReloadInProgress) {
        Stop-Blocked "the Editor is not ready (status '$($status.status)', compiling $($status.compiling))."
    }
    if ($status.playMode -ne 'stopped') { Stop-Blocked "the Editor is in Play Mode ($($status.playMode))." }

    $build = Invoke-Unity @('build', 'status')
    if ($null -eq $build.Json) { Stop-Blocked "the build status is not readable: $($build.Text)" }
    if ($build.Json[0].status -in 'queued', 'building') { Stop-Blocked 'a build is already active.' }

    $test = Invoke-Unity @('test', 'status', '--detail', 'summary')
    if ($null -eq $test.Json) { Stop-Blocked "the test status is not readable: $($test.Text)" }
    if ($test.Json[0].status -notin 'no_tests', 'completed', 'error', 'cancelled', 'canceled', 'failed', 'aborted') {
        Stop-Blocked "a test run is active (status '$($test.Json[0].status)')."
    }

    $scenes = Invoke-Unity @('scene', 'list_open')
    if ($null -eq $scenes.Json -or $scenes.Json.Count -eq 0) { Stop-Blocked "the open scenes are not readable: $($scenes.Text)" }
    foreach ($scene in $scenes.Json) {
        if ($scene.isDirty -or -not $scene.path) { Stop-Blocked "an open scene is dirty or untitled: $($scene.name)" }
    }

    $freeGb = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($root)).AvailableFreeSpace / 1GB
    if ($freeGb -lt $MIN_FREE_GB) { Stop-Blocked ("only {0:N0} GB free on the build drive, {1} GB needed." -f $freeGb, $MIN_FREE_GB) }
}

function Wait-Build {
    param([string]$BuildId)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $nextLine = 1
    while ($timer.Elapsed.TotalMinutes -lt $BUILD_TIMEOUT_MINUTES) {
        Start-Sleep -Seconds $BUILD_POLL_SECONDS
        # The build blocks the Editor's main thread: an unanswered poll means "still building".
        $result = Invoke-Unity @('build', 'status')
        $status = if ($null -ne $result.Json) { $result.Json[0] } else { $null }
        if ($null -ne $status -and $status.status -eq 'completed' -and $status.buildId -eq $BuildId) { return $status }
        if ($timer.Elapsed.TotalMinutes -ge $nextLine) {
            Write-Host ("build: {0:N0} min, {1}" -f $timer.Elapsed.TotalMinutes, ($null -ne $status ? $status.status : 'no answer'))
            $nextLine++
        }
    }
    return $null
}

function New-PlayerBuild {
    $startedAt = [DateTime]::UtcNow
    $commit = (git rev-parse --short HEAD).Trim()
    $isDirty = [bool](git status --porcelain -- Assets Packages ProjectSettings)
    $name = '{0:yyyyMMdd-HHmmss}-{1}' -f [DateTime]::Now, $commit
    $folder = Join-Path $buildRoot $name
    Write-Host "build: $name (uncommitted changes: $isDirty)"
    # An unfocused Editor ticks rarely and would pick the queued build up late.
    Invoke-Unity @('editor', 'set_auto_tick', '--enabled', 'true', '--persist', 'false') | Out-Null
    $start = Invoke-Unity @('build', 'run', '--target', $BUILD_TARGET,
        '--output-path', "Builds/LoadingAudit/$name/$BUILD_OUTPUT",
        '--options', '["Development","DetailedBuildReport"]', '--confirm', 'true')
    $result = if ($null -ne $start.Json) { Wait-Build $start.Json[0].buildId } else { $null }
    Invoke-Unity @('editor', 'set_auto_tick', '--enabled', 'false', '--persist', 'false') | Out-Null

    if ($null -eq $start.Json) { Write-Host "FAILED: the build did not start: $($start.Text)" -ForegroundColor Red; exit 1 }
    if ($null -eq $result) { Write-Host "FAILED: no build result after $BUILD_TIMEOUT_MINUTES min." -ForegroundColor Red; exit 1 }
    if ($result.result -ne 'Succeeded') {
        Write-Host "FAILED: build result '$($result.result)', $($result.totalErrors) errors" -ForegroundColor Red
        $result.errors | Select-Object -First 20 | ForEach-Object { Write-Host "  $($_.message)" }
        exit 1
    }
    foreach ($file in $PLAYER_FILE, $GAME_CODE_FILE) {
        if (-not (Test-Path (Join-Path $folder $file))) { Write-Host "FAILED: the build has no $file." -ForegroundColor Red; exit 1 }
    }

    $layout = Get-ChildItem (Join-Path $root 'Library/com.unity.addressables/BuildReports') -Filter 'buildlayout_*.json' |
        Sort-Object LastWriteTimeUtc | Select-Object -Last 1
    if ($null -ne $layout -and $layout.LastWriteTimeUtc -ge $startedAt) { Copy-Item $layout.FullName $folder }
    else { Write-Warning 'The build wrote no Addressables layout; none copied.' }

    # Marks the build as complete: only folders with this file are run.
    [ordered]@{
        commit = $commit
        uncommittedChanges = $isDirty
        builtAtUtc = $startedAt.ToString('O')
        durationMinutes = [Math]::Round(([DateTime]::UtcNow - $startedAt).TotalMinutes, 1)
    } | ConvertTo-Json | Set-Content (Join-Path $folder 'build-info.json')

    Get-ChildItem $buildRoot -Directory | Where-Object Name -ne $name | ForEach-Object {
        Write-Host "deleting old build $($_.Name)"
        Remove-Item -LiteralPath $_.FullName -Recurse -Force
    }
    $devTrial = Join-Path $root 'Builds/DevTrial'
    if (Test-Path $devTrial) { Write-Host 'deleting Builds/DevTrial'; Remove-Item -LiteralPath $devTrial -Recurse -Force }
}

function Get-NewestBuild {
    if (-not (Test-Path $buildRoot)) { return $null }
    Get-ChildItem $buildRoot -Directory | Where-Object {
        (Test-Path (Join-Path $_.FullName 'build-info.json')) -and (Test-Path (Join-Path $_.FullName $PLAYER_FILE))
    } | Sort-Object Name | Select-Object -Last 1
}

function Test-LogLine {
    param([string]$Path, [string]$Line)
    # Select-String opens the file shared, so the running player keeps writing it.
    (Test-Path $Path) -and [bool](Select-String -LiteralPath $Path -SimpleMatch $Line -Quiet)
}

# Returns the problem, or $null for a good run.
function Invoke-Run {
    param([string]$Exe, [string]$Out)
    New-Item -ItemType Directory $Out | Out-Null
    $log = Join-Path $Out 'player.log'
    $info = [Diagnostics.ProcessStartInfo]::new($Exe)
    $info.UseShellExecute = $false
    # Without the window arguments the player starts in the saved display mode, as for a real player; the tour
    # switches to its 1600x900 window after the launch row is written.
    $window = $KeepDisplay ? @() : @('-screen-fullscreen', '0', '-screen-width', '1600', '-screen-height', '900')
    $arguments = @($PlayerArgs -split '\s+' | Where-Object { $_ }) + $window + @('-logFile', $log,
        '--eaw-loading-tour', $Cycles, '--eaw-restarts', $Restarts, '--eaw-scenario', $scenarioFile, '--eaw-out', $Out,
        '--eaw-setup-wait-ms', $SetupWaitMs, '--eaw-frame-cap', $FrameCap, '--eaw-battle-capture', '0',
        '--eaw-launch-utc-ms', [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())
    foreach ($argument in $arguments) { $info.ArgumentList.Add([string]$argument) }

    $player = [Diagnostics.Process]::Start($info)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $limit = [TimeSpan]::FromMinutes($Cycles * (1 + $Restarts) * $MINUTES_PER_CYCLE + $EXTRA_MINUTES)
    $quitting = $null
    $isTimeout = $false
    try {
        while (-not $player.WaitForExit(2000)) {
            # The player can hang in its own shutdown after its work is written (seen 2026-12-22).
            if ($null -eq $quitting -and (Test-LogLine $log $SHUTDOWN_LINE)) { $quitting = [Diagnostics.Stopwatch]::StartNew() }
            $isHung = $null -ne $quitting -and $quitting.Elapsed.TotalSeconds -ge $QUIT_GRACE_SECONDS
            $isTimeout = $timer.Elapsed -ge $limit
            if ($isHung -or $isTimeout) {
                Write-Host "  ending player $($player.Id): $($isHung ? 'hung in shutdown' : 'over the time limit')"
                $player.Kill()
                $player.WaitForExit()
            }
        }
    }
    finally {
        # Ctrl+C: never leave the started player behind.
        if (-not $player.HasExited) { $player.Kill() }
    }

    if ($isTimeout) { return "no exit after $($limit.TotalMinutes) min" }
    if ($player.ExitCode -ne 0) {
        if (-not (Test-LogLine $log $SHUTDOWN_LINE) -or -not (Test-LogLine $log $DONE_LINE)) { return "exit code $($player.ExitCode)" }
        Write-Host "  note: exit code $($player.ExitCode) after the finished tour's shutdown"
    }
    $csv = Join-Path $Out 'transitions.csv'
    if (-not (Test-Path $csv)) { return 'no transitions.csv: is this a development build?' }
    $rows = @(Import-Csv $csv | Where-Object completed -eq 'true')
    $battles = $Cycles * (1 + $Restarts)
    $expected = [ordered]@{ LaunchToMenu = 1; SkirmishScreenOpen = $Cycles; MenuToBattle = $Cycles; BattleRestart = $Cycles * $Restarts; BattleReveal = $battles; BattleToMenu = $Cycles }
    foreach ($transition in $expected.Keys) {
        $count = @($rows | Where-Object transition -eq $transition).Count
        if ($count -ne $expected[$transition]) { return "$count of $($expected[$transition]) completed $transition rows" }
    }
    return $null
}

if (Get-Process $PLAYER_NAME -ErrorAction Ignore) { Stop-Blocked 'an EmpireAtWar player is already running; one player at a time.' }
if (-not $RunName) { $RunName = '{0:yyyyMMdd-HHmmss}' -f [DateTime]::Now }
$runFolder = Join-Path $root "Logs/LoadingAudit/$RunName"
if (Test-Path (Join-Path $runFolder "${scenarioName}_*")) { Stop-Blocked "$runFolder already has $scenarioName runs; choose another -RunName." }
if ($Build) { Assert-EditorCanBuild }
elseif ($null -eq (Get-NewestBuild)) { Stop-Blocked 'no build in Builds/LoadingAudit. Run once with -Build.' }

if ($Build) { New-PlayerBuild }
$newest = Get-NewestBuild
$exe = Join-Path $newest.FullName $PLAYER_FILE
$firstRunMarker = Join-Path $newest.FullName "first-run-$scenarioName.txt"
$labels = @(1..$Runs | ForEach-Object { '{0:00}' -f $_ })
if (-not (Test-Path $firstRunMarker)) { $labels = @('first') + $labels }

Write-Host "player: $($newest.Name)   runs: $($labels.Count) x $Cycles cycles   output: $runFolder"
$failed = 0
foreach ($label in $labels) {
    $out = Join-Path $runFolder "${scenarioName}_$label"
    Write-Host ("{0:HH:mm:ss} START {1}_{2}" -f [DateTime]::Now, $scenarioName, $label)
    $problem = Invoke-Run -Exe $exe -Out $out
    if ($label -eq 'first') { Set-Content $firstRunMarker $out }
    if ($problem) {
        $failed++
        Write-Host ("{0:HH:mm:ss} FAILED {1}: {2}, see {3}" -f [DateTime]::Now, $label, $problem, (Join-Path $out 'player.log')) -ForegroundColor Red
    }
    else { Write-Host ("{0:HH:mm:ss} DONE {1}" -f [DateTime]::Now, $label) }
}

if (Get-ChildItem $runFolder -Recurse -Filter 'transitions.csv') { & $PYTHON (Join-Path $PSScriptRoot 'compare.py') $runFolder | Out-Host }
if ($failed -gt 0) { Write-Host "$failed of $($labels.Count) runs failed." -ForegroundColor Red; exit 1 }
Write-Host 'All runs done.' -ForegroundColor Green
exit 0
