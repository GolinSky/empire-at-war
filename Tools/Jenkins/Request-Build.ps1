[CmdletBinding()]
param([switch]$PublishGitHub, [switch]$UploadDiagnosticsSymbols)
$ErrorActionPreference = 'Stop'
$path = 'F:\Jenkins\requests\build.json'
if (Test-Path -LiteralPath $path) { throw "A build request is already waiting: $path" }
# Written under another name first, so Jenkins never reads a half-written request.
@{ publishGitHub = [bool]$PublishGitHub; uploadDiagnosticsSymbols = [bool]$UploadDiagnosticsSymbols } | ConvertTo-Json | Set-Content -LiteralPath "$path.tmp" -Encoding ASCII
Move-Item -LiteralPath "$path.tmp" -Destination $path
Write-Host 'Build requested. Jenkins picks it up within a minute while it is running and idle.'
