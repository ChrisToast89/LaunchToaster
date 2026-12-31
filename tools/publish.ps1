# Builds a release copy of LaunchToaster into .\dist.
#
#   powershell -ExecutionPolicy Bypass -File tools\publish.ps1                       # self-contained: runs without installing .NET
#   powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -FrameworkDependent   # small; needs the .NET 10 Desktop Runtime
#   powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -Zip                  # also writes artifacts\LaunchToaster-<version>-win-x64.zip
#
# Both executables publish into the same folder and share one copy of the runtime.
param(
    [switch]$FrameworkDependent,
    [switch]$Zip
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
$artifacts = Join-Path $root 'artifacts'

$running = Get-Process LaunchToaster -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dist*" }
if ($running) { throw "LaunchToaster is running from dist. Exit it (tray icon > Exit) and run this again." }
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$common = @('-c', 'Release', '-r', 'win-x64', '-p:DebugType=none', '-o', $dist)
$common += if ($FrameworkDependent) { @('--no-self-contained', '-p:SelfContained=false') } else { @('--self-contained', '-p:SelfContained=true') }

foreach ($proj in 'src\LaunchToaster\LaunchToaster.csproj', 'src\LaunchToaster.Organize\LaunchToaster.Organize.csproj') {
    dotnet publish (Join-Path $root $proj) @common
    if ($LASTEXITCODE) { throw "publish failed: $proj" }
}

foreach ($doc in 'README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'CHANGELOG.md') {
    if (Test-Path (Join-Path $root $doc)) { Copy-Item (Join-Path $root $doc) $dist }
}
# The user guide and configuration reference travel with the app (screenshots stay online).
New-Item -ItemType Directory -Force (Join-Path $dist 'docs') | Out-Null
foreach ($doc in 'USER-GUIDE.md', 'CONFIGURATION.md') {
    if (Test-Path (Join-Path $root "docs\$doc")) { Copy-Item (Join-Path $root "docs\$doc") (Join-Path $dist 'docs') }
}

# Every file of this build, so --install can tell its own files from anyone else's.
$manifest = Join-Path $dist 'build-files.txt'
$files = @(Get-ChildItem $dist -Recurse -File | ForEach-Object { $_.FullName.Substring($dist.Length + 1) }) + 'build-files.txt'
[IO.File]::WriteAllLines($manifest, ($files | Sort-Object -Unique))

if ($Zip) {
    New-Item -ItemType Directory -Force $artifacts | Out-Null
    $zipPath = Join-Path $artifacts "LaunchToaster-$version-win-x64.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath }
    Compress-Archive -Path "$dist\*" -DestinationPath $zipPath
    Write-Host "Zip: $zipPath ($([int]((Get-Item $zipPath).Length / 1MB)) MB)"
}
$size = [int]((Get-ChildItem $dist -Recurse | Measure-Object Length -Sum).Sum / 1MB)
Write-Host "LaunchToaster $version published to $dist ($size MB)"
