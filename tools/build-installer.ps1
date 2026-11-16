# Builds the release downloads into .\artifacts: the portable zip, the setup exe and SHA256SUMS.txt.
#
#   powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1
#
# Needs Inno Setup 6 (winget install JRSoftware.InnoSetup).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version

$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }

$artifacts = Join-Path $root 'artifacts'
if (Test-Path $artifacts) { Remove-Item $artifacts -Recurse -Force }

& (Join-Path $PSScriptRoot 'publish.ps1') -Zip
& $iscc "/DAppVersion=$version" (Join-Path $root 'installer\LaunchToaster.iss') | Out-Host
if ($LASTEXITCODE) { throw "installer build failed" }

Get-ChildItem $artifacts -File | Where-Object Name -ne 'SHA256SUMS.txt' |
    ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } |
    Set-Content (Join-Path $artifacts 'SHA256SUMS.txt')
Get-ChildItem $artifacts -File | ForEach-Object { "{0,6} MB  {1}" -f [int]($_.Length / 1MB), $_.Name }
