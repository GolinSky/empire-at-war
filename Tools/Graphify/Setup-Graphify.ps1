$ErrorActionPreference = 'Stop'
# One-time per clone/user. Installs Graphify, builds the graph, installs git hooks and
# registers a hidden sign-in task that keeps the graph current. Safe to repeat.
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $projectRoot

uv tool install 'graphifyy[watch,mcp]'
if ($LASTEXITCODE -ne 0) { throw 'Installing graphifyy failed.' }
[Environment]::SetEnvironmentVariable('GRAPHIFY_NO_BACKUP', '1', 'User')
$env:GRAPHIFY_NO_BACKUP = '1'

$toolScripts = Split-Path -Parent (Get-Command graphify -ErrorAction Stop).Source
$toolRoot = Join-Path $env:APPDATA 'uv/tools/graphifyy/Scripts'
$pythonw = Join-Path $toolRoot 'pythonw.exe'
if (-not (Test-Path -LiteralPath $pythonw)) { throw "Missing $pythonw (graphify found in $toolScripts)." }

if (-not (Test-Path -LiteralPath 'graphify-out/graph.json')) {
    graphify extract . --code-only --no-viz
    if ($LASTEXITCODE -ne 0) { throw 'Initial graph build failed.' }
    graphify cluster-only . --no-viz
    if ($LASTEXITCODE -ne 0) { throw 'Initial clustering failed.' }
}
graphify hook install
if ($LASTEXITCODE -ne 0) { throw 'graphify hook install failed.' }

$taskName = 'empire-at-war Graphify'
$userId = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$action = New-ScheduledTaskAction -Execute $pythonw -WorkingDirectory $projectRoot `
    -Argument ('"' + (Join-Path $PSScriptRoot 'watch_service.py') + '"')
$triggers = @(
    (New-ScheduledTaskTrigger -AtLogOn -User $userId),
    (New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5))
)
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
$principal = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Limited
$task = New-ScheduledTask -Action $action -Trigger $triggers -Settings $settings -Principal $principal `
    -Description 'Keep the Graphify code graph current (stock graphify watch); restarts within 5 min if it exits.'
Register-ScheduledTask -TaskName $taskName -InputObject $task -Force | Out-Null
Start-ScheduledTask -TaskName $taskName
Get-ScheduledTask -TaskName $taskName | Select-Object TaskName, State
