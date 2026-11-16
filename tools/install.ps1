# Builds LaunchToaster and installs it on this PC (per-user; no admin needed).
#
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1                        # to D:\Apps\LaunchToaster
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1 -Folder "C:\Tools\LaunchToaster"
#
# The installed copy is what you run day to day; this repo (and its dist\ folder) is only for development.
# Re-run to update: the running shelf is closed, files replaced, registration refreshed.
param([string]$Folder = 'D:\Apps\LaunchToaster')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

& (Join-Path $PSScriptRoot 'publish.ps1')
$exe = Join-Path $root 'dist\LaunchToaster.exe'
$p = Start-Process $exe -ArgumentList @('--install', "`"$Folder`"", '--quiet') -Wait -PassThru
Get-Content (Join-Path $env:TEMP 'launchtoaster-install.log') -Tail 12
if ($p.ExitCode -ne 0) { throw "Install failed (exit $($p.ExitCode)). See the log above." }
Write-Host "Installed to $Folder. Start LaunchToaster from the Start menu."
