<#
.SYNOPSIS
    Builds the reusable RTS package folder and commits it to a local git repository there.

.DESCRIPTION
    Runs `unity command rts_core_package_build` in the open Editor, then commits the output with the package version as
    the message. Never adds a remote, pushes or tags. See Tools/RtsCore/README.md.

.EXAMPLE
    pwsh -File Tools/RtsCore/Build-Package.ps1 -Output F:\Private\rts-core
#>
[CmdletBinding()]
param([string]$Output = 'F:\Private\rts-core')

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

function Invoke-Git {
    & git -C $Output @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed with exit code $LASTEXITCODE" }
}

Push-Location (Resolve-Path "$PSScriptRoot/../..")
try {
    $json = & unity command rts_core_package_build --output $Output.Replace('\', '/') --timeout 600 --json | Out-String
    if ($LASTEXITCODE -ne 0) { throw "rts_core_package_build failed with exit code ${LASTEXITCODE}: $json" }
}
finally { Pop-Location }

$summary = $json | ConvertFrom-Json
$summary | ConvertTo-Json -Depth 5

if (-not (Test-Path -LiteralPath "$Output/.git")) { Invoke-Git init --quiet --initial-branch=main }
# Keep the files byte for byte as Unity copied them.
Invoke-Git config core.autocrlf false
Invoke-Git config core.longpaths true
Invoke-Git add --all
if (-not (& git -C $Output status --porcelain)) {
    Write-Host 'The package did not change; nothing to commit.'
    return
}
Invoke-Git commit --quiet -m $summary.version
Invoke-Git log -1 --oneline --shortstat
