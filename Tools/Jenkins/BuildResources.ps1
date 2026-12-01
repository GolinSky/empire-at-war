$ErrorActionPreference = 'Stop'
$policy = Get-Content -LiteralPath "$PSScriptRoot\ResourcePolicy.json" -Raw | ConvertFrom-Json
Add-Type -AssemblyName Microsoft.VisualBasic

function Assert-PlainPath([string]$Path) {
    $item = [IO.Path]::GetFullPath($Path)
    while ($item) {
        if ((Test-Path -LiteralPath $item) -and ((Get-Item -LiteralPath $item -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point rejected: $item"
        }
        $item = [IO.Path]::GetDirectoryName($item)
    }
}

function Get-DirectoryGiB([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    $size = Get-ChildItem -LiteralPath $Path -File -Recurse -Force | Measure-Object Length -Sum
    return $size.Sum / 1GB
}

# WMI cancels calls (0x80041032) under memory pressure; build 90 died on that while Unity was healthy.
function Get-UnityProcesses {
    for ($attempt = 1; ; $attempt++) {
        try { return @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -OperationTimeoutSec 30) }
        catch [Microsoft.Management.Infrastructure.CimException] {
            if ($attempt -ge 3) { throw }
            Start-Sleep -Seconds 5
        }
    }
}

function Assert-CiIdle {
    $active = @(Get-UnityProcesses | Where-Object { $_.CommandLine -like '*F:\UnityCI\empire-at-war*' })
    if ($active.Count) { throw "CI Editor still active: $($active.ProcessId -join ',')" }
    $lock = 'F:\UnityCI\empire-at-war\Temp\UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        $handle = [IO.File]::Open($lock, 'Open', 'ReadWrite', 'None')
        $handle.Dispose()
    }
}

function Write-ResourceSample([switch]$Preflight, [string]$Stage = 'build') {
    # GlobalMemoryStatusEx, not WMI: sampling must keep working when RAM runs low.
    $ram = ([Microsoft.VisualBasic.Devices.ComputerInfo]::new()).AvailablePhysicalMemory / 1GB
    $roots = @('F:\', 'C:\', [IO.Path]::GetPathRoot($env:TEMP), [IO.Path]::GetPathRoot($env:TMP), [IO.Path]::GetPathRoot($env:LOCALAPPDATA)) | Select-Object -Unique
    $volumes = [ordered]@{}
    $failures = @()
    foreach ($root in $roots) {
        $free = ([IO.DriveInfo]::new($root)).AvailableFreeSpace / 1GB
        $volumes[$root] = [math]::Round($free, 3)
        $required = $policy.DiskReserveGiB
        if ($Preflight) {
            $growth = $policy.AdditionalPeakGiB.PSObject.Properties[$root]
            if ($null -eq $growth) { throw "No measured/estimated disk budget configured for $root" }
            $required += $growth.Value
        }
        if ($free -lt $required) { $failures += "Disk $root has $([math]::Round($free,2)) GiB; requires $required GiB." }
    }
    $sample = [ordered]@{Utc=[DateTime]::UtcNow.ToString('o');Stage=$Stage;AvailableRamGiB=[math]::Round($ram,3);FreeDiskGiB=$volumes;Failures=$failures}
    $sample | ConvertTo-Json -Compress | Add-Content -LiteralPath "$env:WORKSPACE\artifacts\resources.jsonl" -Encoding UTF8
    if ($failures.Count) { throw ($failures -join ' ') }
}
