# Builds LaunchToaster and installs it on this PC (per-user; no admin needed).
#
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1 -Folder "C:\Tools\LaunchToaster"
#
# Without -Folder it updates the copy already installed this way, or else installs to
# %LOCALAPPDATA%\Programs\LaunchToaster. The folder must be new, empty or an earlier install,
# because uninstalling removes it.
#
# The installed copy is what you run day to day; this repo (and its dist\ folder) is only for development.
# Re-run to update: the running shelf is closed, files replaced, registration refreshed.
param([string]$Folder)
$ErrorActionPreference = 'Stop'
if (-not $Folder) {
    $Folder = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LaunchToaster' -ErrorAction SilentlyContinue).InstallLocation
    if (-not $Folder) {
        # Or wherever the Start menu entry points, if that's an earlier install.
        $lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'LaunchToaster.lnk'
        if (Test-Path $lnk) {
            $dir = Split-Path (New-Object -ComObject WScript.Shell).CreateShortcut($lnk).TargetPath -Parent
            if ($dir -and (Test-Path (Join-Path $dir 'install.json'))) { $Folder = $dir }
        }
    }
    if (-not $Folder) { $Folder = Join-Path $env:LOCALAPPDATA 'Programs\LaunchToaster' }
}
# A trailing \ would escape the closing quote below; a bare drive keeps its root as C:\.
$Folder = $Folder.TrimEnd('\')
if ($Folder -match '^[A-Za-z]:$') { $Folder += '\.' }
$root = Split-Path $PSScriptRoot -Parent

& (Join-Path $PSScriptRoot 'publish.ps1')
$exe = Join-Path $root 'dist\LaunchToaster.exe'
$p = Start-Process $exe -ArgumentList @('--install', "`"$Folder`"", '--quiet') -Wait -PassThru
Get-Content (Join-Path $env:TEMP 'launchtoaster-install.log') -Tail 12
if ($p.ExitCode -ne 0) { throw "Install failed (exit $($p.ExitCode)). See the log above." }
Write-Host "Installed to $Folder. Start LaunchToaster from the Start menu."
