# Regenerates the documentation screenshots in docs\screenshots, off-screen (no window opens and
# no settings are saved).
#
#   powershell -ExecutionPolicy Bypass -File tools\screenshots.ps1 -Library <demo library folder>
#
# Use a demo library, not your own, so the pictures show nothing personal. It should have:
#   - groups named Internet and Office (any apps)
#   - Office\Scratch: a real sub-folder with a few documents
#   - Office\Screens.lnk: a shortcut to a folder of images (for the sub-folder list)
#   - an app named Firefox (for the per-app icon picker)
# -Desktop is a stand-in desktop folder for the Desktop group picture (a few files and folders);
# without it that picture is skipped. Your real desktop is never shown.
# Icons come from the apps installed on the machine that runs this.
param(
    [Parameter(Mandatory)] [string]$Library,
    [string]$Desktop,
    [string]$Exe
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Exe) {
    $Exe = Get-ChildItem (Join-Path $root 'src\LaunchToaster\bin\Release') -Recurse -Filter LaunchToaster.exe -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $Exe) { throw "Build first: dotnet build src\LaunchToaster -c Release" }
}
$out = Join-Path $root 'docs\screenshots'
New-Item -ItemType Directory -Force $out | Out-Null
$wall = '#8E9AA6'   # a plain gray stands in for the wallpaper behind the floating icons

function Shot([string]$name, [string[]]$arguments) {
    $png = Join-Path $out $name
    $p = Start-Process $Exe -ArgumentList (@('--render', "`"$png`"", '--library', "`"$Library`"") + $arguments) -PassThru -Wait -WindowStyle Hidden
    if (-not (Test-Path $png)) { throw "No $name (see %TEMP%\launchtoaster-render-error.txt)" }
    Write-Host "  $name"
}

Write-Host "Rendering to $out"
Shot 'column-windows.png'   @('--theme', 'windows', '--backdrop', $wall, '--shelf-icon', '40', '--open', 'Office', '--width', '520', '--height', '1000')
Shot 'column-dark.png'      @('--theme', 'dark', '--backdrop', '#1E1E1E', '--shelf-icon', '40', '--open', 'Internet', '--width', '520', '--height', '1000')
Shot 'subfolder.png'        @('--theme', 'windows', '--backdrop', $wall, '--shelf-icon', '40', '--open', 'Office', '--sub', 'Screens', '--sort', 'date-desc', '--width', '520', '--height', '1000')
Shot 'subfolder-scratch.png' @('--theme', 'light', '--backdrop', $wall, '--shelf-icon', '40', '--open', 'Office', '--sub', 'Scratch', '--sort', 'size-desc', '--width', '520', '--height', '1000')
Shot 'search.png'           @('--theme', 'windows', '--backdrop', $wall, '--shelf-icon', '40', '--search', 'libre', '--width', '520', '--height', '1000')
Shot 'settings.png'         @('--window', 'settings', '--theme', 'dark', '--library-label', 'C:\Users\you\Documents\LaunchToaster Library', '--width', '460', '--height', '1000')
# Needs an app whose shortcut points at its program (so "From the app" has icons) and an icon pack.
Shot 'app-icon-picker.png'  @('--window', 'appicon', '--app', 'Firefox', '--theme', 'dark', '--width', '640', '--height', '560')
Shot 'add-from-start.png'   @('--window', 'startapps', '--theme', 'dark', '--apps', '"Calculator,Camera,Clock,File Explorer,Media Player,Microsoft Store,Notepad,Paint,Photos,Settings,Snipping Tool"', '--width', '440', '--height', '600')
if ($Desktop) {
    Shot 'desktop-group.png' @('--theme', 'windows', '--backdrop', $wall, '--shelf-icon', '40', '--desktop', "`"$Desktop`"", '--open', 'Desktop', '--width', '520', '--height', '1000')
}
