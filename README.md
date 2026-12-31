# LaunchToaster

A tidy, vertical app launcher for Windows 11 that sits on the edge of your screen.

[![CI](https://github.com/ChrisToast89/LaunchToaster/actions/workflows/ci.yml/badge.svg)](https://github.com/ChrisToast89/LaunchToaster/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/ChrisToast89/LaunchToaster)](https://github.com/ChrisToast89/LaunchToaster/releases/latest)
[![MIT License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<p align="center">
  <img src="docs/screenshots/hero-desktop.jpg" width="100%" alt="LaunchToaster docked on the left edge of a Windows 11 desktop, with its AI group open beside the column">
</p>

LaunchToaster keeps your apps in a single column of icons along the left or right edge. Your
favorites are pinned at the top. Everything else lives in **groups**, one colored tile each, which
open beside the column when you click them or rest the cursor on them. It doesn't replace the Start
menu or the taskbar. It gives your apps, links and working files a well-organized home so they stop
piling up on the desktop.

<p>
  <img src="docs/screenshots/column-windows.png" width="260" alt="LaunchToaster on the left edge in Windows accent colors, with the Office group open in a flyout">
  <img src="docs/screenshots/column-dark.png" width="260" alt="LaunchToaster in the dark theme with the Internet group open">
  <img src="docs/screenshots/desktop-group.png" width="260" alt="The Desktop group listing This PC, the Recycle Bin and the files on the desktop">
</p>

## Features

- **One column, nothing in the way.** Pinned apps, then a tile per group. By default there's no
  background or frame: the icons float on your desktop, and the search, pin and ⋯ buttons appear only
  when you hover.
- **Groups that open where you are.** Click a group, or just rest the cursor on it, and its apps open
  in a flyout right beside it. Flyouts stay on screen and clear of the taskbar.
- **Sub-folders for links, documents and screenshots.** A group can hold real folders or live links to
  folders such as Screenshots. Browse them in the flyout as a list you can sort by name, size, type or
  date. Files open with their usual app and drag out as ordinary files.
- **Your desktop, without the clutter.** A Desktop group shows everything on your desktop, live, with
  its folders a click from File Explorer. One setting hides Windows' desktop icons so the desktop
  itself stays clean.
- **Type to launch.** Start typing anywhere on the shelf. Initials work too: `vs` finds Visual Studio.
- **Your icons, your way.** Sizes from 16 to 128 px for the shelf, each group and sub-folder lists.
  Pick a symbol and color for each group, and any icon for any app. Icon packs are supported,
  including Stardock IconPackager `.ip` packages.
- **Docked or summoned.** Reserve a strip of the screen like the taskbar, or keep the shelf hidden
  until you double-tap Ctrl or rest on the edge handle.
- **Follows Windows.** It uses your accent color (like the Start menu) or light and dark themes,
  handles per-monitor scaling, and copes with Explorer restarts and fullscreen games.
- **Add apps from Start.** Pick any app in your Start menu, Store apps included, from a searchable
  list. Or drop programs, shortcuts, files and folders onto the shelf.
- **One-step import** from your desktop, Start menu and Store apps, with a review before anything
  changes and an undo afterwards.
- **Finds missing apps.** Shortcuts to uninstalled apps are dimmed and can be cleared in one go.
- **Keyboard and screen-reader friendly. No animations, no network access, no telemetry.**

## More pictures

<p>
  <img src="docs/screenshots/subfolder.png" width="260" alt="A Screenshots folder link open inside the Office group, listed newest first">
  <img src="docs/screenshots/search.png" width="260" alt="Typing libre finds the four LibreOffice apps">
  <img src="docs/screenshots/add-from-start.png" width="260" alt="Add apps from Start: a searchable list of Start menu apps, two picked, to be added to the Media group">
</p>

## Install

Download from the [**Releases**](https://github.com/ChrisToast89/LaunchToaster/releases/latest) page:

- **`LaunchToaster-<version>-setup.exe`** installs for your user only, so there's no admin prompt. It
  adds a Start menu entry and can start LaunchToaster when you sign in. Uninstall from Settings >
  Apps.
- **`LaunchToaster-<version>-win-x64.zip`** is the portable version. Unzip it anywhere and run
  `LaunchToaster.exe`.

Both include everything needed, so you don't have to install .NET. LaunchToaster needs Windows 10
version 1809 or later (64-bit) and is designed for Windows 11.

The downloads aren't code-signed yet, so Windows SmartScreen may say *"Windows protected your PC"*.
Choose **More info > Run anyway**. `SHA256SUMS.txt` on the release lets you check the files.

## Quick start

1. Start LaunchToaster. The first time, it offers to **import your apps**. Review the suggested
   groups, then import. Desktop shortcuts are moved in, Start menu shortcuts copied, and **Undo last
   import** puts everything back. Add more any time with ⋯ > **Add from Start…**
2. **Click a group** (or rest the cursor on it) to see its apps, then click one to launch it.
3. **Start typing** to search; Enter launches the top match.
4. **Right-click** anything for its options: change icons, sizes and layouts, add sub-folders, pin
   apps.
5. ⋯ > **Settings** to dock or summon, pick a side and monitor, choose a theme, and more.

## Documentation

- **[User guide](docs/USER-GUIDE.md)**: everything the shelf does, from groups and sub-folders to
  icons, the tray menu and keyboard use.
- **[Configuration reference](docs/CONFIGURATION.md)**: every setting, `settings.json`, file locations
  and command-line options.
- **[Changelog](CHANGELOG.md)**: what changed in each version.

## Status

LaunchToaster is a hobby project by one person, used daily on Windows 11. It's free, with no
paid tiers and no plans for any. Bug reports and ideas are welcome as
[issues](https://github.com/ChrisToast89/LaunchToaster/issues); see [CONTRIBUTING.md](CONTRIBUTING.md).
Please report security problems privately, as [SECURITY.md](SECURITY.md) explains.

## Privacy

LaunchToaster makes no network connections and collects nothing. Launch history, which feeds Recent
and search ranking, stays on your PC in `%APPDATA%\LaunchToaster\usage.json`. Clear it from the
Recent group's right-click menu.

## Building from source

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet build
dotnet test
powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -Zip         # self-contained build in dist\, zip in artifacts\
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1      # zip + setup.exe + SHA256SUMS.txt (needs Inno Setup 6)
powershell -ExecutionPolicy Bypass -File tools\install.ps1              # build and install a copy for yourself
```

`LaunchToaster.exe --render out.png …` draws the shelf or a window to an image without opening
anything. It's handy for testing UI changes. `tools\screenshots.ps1` uses it to rebuild the
documentation screenshots. See the [configuration reference](docs/CONFIGURATION.md#command-line).

| Path | Contents |
|---|---|
| `src/LaunchToaster.Core` | Settings, library, sub-folder browsing, categorizer, importer, usage history, `.lnk` handling. No UI |
| `src/LaunchToaster` | The WPF app: the shelf, flyouts, docking, hotkeys, edge handle, tray icon, settings, import and icon pickers |
| `src/LaunchToaster.Organize` | The `launchtoaster-organize` command-line importer |
| `tests/LaunchToaster.Tests` | Unit tests for Core |
| `installer/` | Inno Setup script for the setup exe |
| `tools/` | Publish, installer, install and screenshot scripts |

Releases are built by GitHub Actions when a `v*` tag is pushed. See [docs/RELEASING.md](docs/RELEASING.md).

## License

LaunchToaster is released under the [MIT License](LICENSE). The downloads include the .NET runtime
(MIT). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for attributions and trademarks.
LaunchToaster is not affiliated with Microsoft or Stardock.
