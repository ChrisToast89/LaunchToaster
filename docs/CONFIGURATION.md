# Configuration reference

Most people only need the **Settings** window: ⋯ > Settings…, or the tray icon > Options > Settings….
Every change applies straight away; there is no Save button. This page lists each setting, the files
LaunchToaster keeps, and its command-line options.

- [Settings window](#settings-window)
- [Settings you change from the shelf](#settings-you-change-from-the-shelf)
- [Files and folders](#files-and-folders)
- [settings.json](#settingsjson)
- [Command line](#command-line)

## Settings window

<img src="screenshots/settings.png" width="380" alt="The Settings window: Layout, Placement and Showing and hiding sections">

### Layout

| Setting | Default | What it does |
|---|---|---|
| Column / Panel | Column | **Column**: one icon wide, groups open in a flyout beside it. **Panel**: a wider grid where groups open in place |
| Open groups on hover | On | Resting the cursor on a group opens it; it closes soon after the cursor moves away. Clicking keeps it open. Column only |
| Hover time (groups) | 600 ms | How long the cursor must rest on a group before it opens (100–1500 ms) |
| Show buttons only on hover | On | Search, pin and ⋯ appear only when the cursor rests on the shelf (for the handle's hover time below) and hide half a second after it leaves. Column only |

### Placement

| Setting | Default | What it does |
|---|---|---|
| Docked / Summoned | Docked | **Docked** reserves a strip of the screen like the taskbar. **Summoned** stays hidden until called (see Showing and hiding) |
| Screen edge | Left | Left or right |
| Monitor | Main display | Which display the shelf lives on |
| Width | 280 | Panel layout only: the shelf's width (160–900). The column sizes itself to its icons |

### Showing and hiding

| Setting | Default | What it does |
|---|---|---|
| Double-tap Ctrl to show or hide the shelf | On | Two quick taps of Ctrl. Doesn't interfere with Ctrl shortcuts such as Ctrl+C |
| Key shortcut | None | Click the box and press a combination, e.g. Ctrl+Alt+Space. Clear removes it. A combination another app already uses is reported |
| Show a handle on the screen edge | On | Summoned mode: a small bar on the edge. Rest on it to peek, click to open, drag to move it |
| Hover time (handle) | 600 ms | How long the cursor must rest on the handle before the shelf peeks out. Also the delay before the hidden buttons appear |
| Hide after launching an app | On | Summoned mode: the shelf hides once you launch something |

### Appearance

| Setting | Default | What it does |
|---|---|---|
| Theme | Windows theme colors | **Windows theme colors** uses the Start menu's accent palette, and group tiles take shades of your accent. **Same as Windows**, **Light** and **Dark** use neutral colors, with a distinct color per group |
| Background | None | **None**: icons float on the desktop. **See-through** or **Solid** put a panel behind them |
| Icons in groups | 44 px | Default icon size inside open groups (16–128) |
| Shelf icons | 44 px | Size of pinned apps and group tiles in the column (16–128) |
| Show names under icons by default | Off | Off keeps things compact, and names appear on hover. Names never show below 36 px |
| Show recently used apps | On | A Recent group with the apps you launched last |
| How many | 8 | Number of recent apps (1–20) |

### Icon packs

| Setting | Default | What it does |
|---|---|---|
| Use a pack's icon automatically when it's named after the app | On | An icon whose file name matches an app's name, or its program's name, replaces the app's icon. A hand-picked icon still wins |
| Pack list | Empty | Folders of .ico/.png icons, searched top to bottom. **Add folder…**, **Import package…** (a Stardock .ip or a .zip), **Move up**, **Remove** |

Imported packages are unpacked to `%APPDATA%\LaunchToaster\Icon packs\<name>`.

### Library

| Setting | What it does |
|---|---|
| Library folder | Where your groups and shortcuts live. **Change…** points LaunchToaster at another folder; nothing is moved |
| Show my desktop as a group | On. A **Desktop** group shows your desktop live (its folders open in File Explorer), led by the system icons turned on in Windows' Desktop icon settings (This PC, Recycle Bin…), plus any files loose in the library folder |
| Hide the icons on the Windows desktop | Windows' own "Show desktop icons" setting, shown and changed here. Not stored in `settings.json`: Windows keeps it |
| Import apps… | Opens the import wizard (desktop, Start menu, Store apps) |
| Remove N missing shortcuts… | Sends shortcuts to uninstalled apps to the Recycle Bin, after listing them |

### Startup

| Setting | Default | What it does |
|---|---|---|
| Start with Windows (when you sign in) | Off; the setup offers it, ticked | Adds LaunchToaster to your sign-in apps (`HKCU\...\CurrentVersion\Run`). Also in the ⋯ menu and the tray icon's Options. Shows as off if Windows' Settings > Apps > Startup has it turned off; turning it on here turns that back on too. |

## Settings you change from the shelf

These are saved too, but you set them by right-clicking, dragging or using the wheel rather than in
the Settings window:

| Setting | Where |
|---|---|
| A group's icon, color, or app-preview tile | Right-click the group > Change icon… / Show apps on the tile |
| A group's own icon size | Right-click the group > Icon size in this group, or Ctrl+wheel over its flyout |
| A group's layout | Right-click the group > Show apps as > Icons / Icons with names / List |
| Group order and app order | Drag them, or right-click > Move up / Move down / Sort A to Z |
| An app's icon | Right-click the app > Change icon… |
| A sub-folder's sort order | The Name / Size / Type / Date bar in the open sub-folder |
| Sub-folder list icon size | Ctrl+wheel over an open sub-folder (16 px by default) |
| Edge handle position | Drag the handle along the edge |

## Files and folders

| Path | Contents |
|---|---|
| `Documents\LaunchToaster Library` | **Your library**, the default location. Each folder is a group, and each shortcut in it is an app. Folders inside a group are its sub-folders. `Pinned` holds the pinned apps. Files directly in the library show in the **Desktop** group (or in **Unsorted** when the Desktop group is off) |
| Your desktop and the Public desktop | Shown live as the **Desktop** group. Nothing is copied |
| `%APPDATA%\LaunchToaster\diagnostics.log` | Running notes for tracking down problems: resource use every 15 minutes, sleep/wake, lock/unlock, display changes, fullscreen apps, messages, UI stalls over 5 seconds, and render restarts. Up to 1 MB, then it starts a new file |
| `%APPDATA%\LaunchToaster\error.log` | Details of errors LaunchToaster recovered from |
| `%APPDATA%\LaunchToaster\settings.json` | All settings (see below) |
| `%APPDATA%\LaunchToaster\usage.json` | Launch history for Recent and search ranking. Clear it from the Recent group's right-click menu |
| `%APPDATA%\LaunchToaster\categories.json` | The import wizard's rules for suggesting groups. Created on first import and safe to edit |
| `%APPDATA%\LaunchToaster\logs\` | One log per import, used by **Undo last import** |
| `%APPDATA%\LaunchToaster\Icon packs\` | Icon packages you imported |
| `%LOCALAPPDATA%\Programs\LaunchToaster` | The program, when installed with the setup. Your settings and library are elsewhere |

The library is just files, so you can rearrange it in Explorer while LaunchToaster runs, back it up,
or sync it. Uninstalling never touches it.

## settings.json

Edit it only while LaunchToaster isn't running (tray icon > Exit), or your changes may be
overwritten. If the file can't be read, LaunchToaster starts with defaults and keeps the broken copy
as `settings.json.bad`. Sizes are in device-independent pixels (at 100 % scaling, 1 = one screen
pixel).

| Key | Type | Default | Meaning |
|---|---|---|---|
| `LibraryPath` | path | `Documents\LaunchToaster Library` | The library folder. Environment variables such as `%USERPROFILE%` are expanded |
| `Layout` | `Column` \| `Panel` | `Column` | |
| `Mode` | `Docked` \| `Summoned` | `Docked` | |
| `Edge` | `Left` \| `Right` | `Left` | |
| `Monitor` | string | main display | Device name such as `\\.\DISPLAY2` |
| `Width` | number | 280 | Panel layout width (160–900) |
| `IconSize` | number | 44 | Default icon size in groups (16–128) |
| `ShelfIconSize` | number | = `IconSize` | Pinned apps and group tiles (16–128) |
| `FolderIconSize` | number | 16 | Sub-folder list icons (16–128) |
| `SectionIconSizes` | {group: number} | {} | Per-group icon sizes |
| `FlyoutColumns` | number | 5 | Most icons per row in a flyout (1–12). Tiny icons get three more |
| `HoverOpenGroups` | bool | true | |
| `GroupHoverMs` | number | 600 | 100–3000 |
| `HoverShowsButtons` | bool | true | |
| `DoubleTapCtrl` | bool | true | |
| `HotKey` | string | "" | e.g. `"Ctrl+Alt+Space"` |
| `ShowHandle` | bool | true | |
| `HandleHoverMs` | number | 600 | 0–3000 |
| `HandleOffset` | number | 0.5 | Handle position: 0 = top of the screen, 1 = bottom |
| `HideAfterLaunch` | bool | true | |
| `Theme` | `Windows` \| `System` \| `Light` \| `Dark` | `Windows` | `System` is "Same as Windows" |
| `Background` | `None` \| `Translucent` \| `Solid` | `None` | `Translucent` is "See-through" |
| `ShowNames` | bool | false | |
| `ShowRecent` | bool | true | |
| `ShowDesktopGroup` | bool | true | The Desktop group |
| `RecentCount` | number | 8 | 1–40 |
| `SectionOrder` | [group] | [] | Group order; unlisted groups follow alphabetically |
| `ItemOrder` | {group: [file names]} | {} | App order within groups |
| `GroupStyles` | {group: style} | {} | `Glyph` (icon-font code, e.g. `"E943"`), `Color` (`"#RRGGBB"`), `Preview` (bool), `View` (`Icons` \| `NamedIcons` \| `List`) |
| `AppIcons` | {shortcut file: icon} | {} | Hand-picked icons: `"C:\\icons\\app.png"` or `"C:\\path\\file.dll,12"` (an icon index) |
| `IconPacks` | [folder] | [] | In priority order |
| `MatchIconPacks` | bool | true | |
| `FolderSorts` | {folder path: sort} | {} | `{"Key": "Date", "Descending": true}`. Key is `Name`, `Size`, `Type` or `Date` |
| `CollapsedSections` | [group] | [] | Panel layout: groups shown collapsed |
| `FirstRunDone` | bool | false | Set once the first-run import has been offered |

## Command line

### LaunchToaster.exe

| Option | Does |
|---|---|
| *(none)* | Starts the shelf. A second launch just shows the running one |
| `--exit` | Asks the running shelf to exit cleanly (it gives back its docked strip) |
| `--install [folder] [--quiet]` | Copies the app into a folder (default `%LOCALAPPDATA%\Programs\LaunchToaster`), adds a Start menu entry and an entry in Settings > Apps. Mainly for development; most people use the setup |
| `--uninstall [--quiet]` | Removes a copy installed with `--install`. Your library and settings are kept |
| `--render out.png [options]` | Draws the shelf or a window to a PNG without opening anything, for screenshots and testing. See below |

`--render` options:

| Option | Does |
|---|---|
| `--library <folder>` | Render this library instead of yours |
| `--desktop <folder>\|none\|real` | What the Desktop group shows. Renders leave your real desktop out unless you say `real` |
| `--theme windows\|light\|dark` | Theme |
| `--backdrop #RRGGBB` | Color standing in for the wallpaper |
| `--width N --height N --scale N` | Image size in DIPs, and pixel scale (default 280 × 900 at 1.5) |
| `--icon N`, `--shelf-icon N` | Icon sizes |
| `--layout column\|panel`, `--background none\|translucent\|solid`, `--names` | Layout and look |
| `--open <group>` | Open a group's flyout |
| `--view icons\|named\|list` | The open group's layout |
| `--sub "A/B"` | Open sub-folders of the open group |
| `--sort name\|size\|type\|date[-desc]` | Sort the open sub-folder |
| `--search <text>` | Show search results |
| `--icon-pack <folder>` | Use an icon pack |
| `--window settings\|import\|welcome\|appicon\|startapps` | Render a window instead of the shelf (`appicon` needs `--app "<name>"`; `import` takes `--scan`; `settings` takes `--library-label <text>` to hide your real path; `startapps`, the Add from Start list, takes `--apps "Name,Name"` to show only those apps) |

Render errors go to `%TEMP%\launchtoaster-render-error.txt`. `tools\screenshots.ps1` uses these
options to rebuild the screenshots in this documentation.

### launchtoaster-organize.exe

The import, for scripting. It works on the library in your settings.

```
launchtoaster-organize plan  [--out <file>] [--no-desktop] [--no-startmenu] [--no-apps]
launchtoaster-organize apply [--plan <file>]
launchtoaster-organize undo  [--log <file>]
```

- **plan** scans and writes a plan, changing nothing. You can edit an entry's `"Category"` or set
  `"Action": "Skip"`.
- **apply** carries the plan out: desktop shortcuts are moved, Start menu shortcuts copied, Store
  apps given new shortcuts.
- **undo** reverses the most recent apply, or the given log.

Run it with no arguments for help and the paths it uses.
