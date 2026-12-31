# Changelog

## 0.9.1

- **Start with Windows in the menus.** The ⋯ menu and the tray icon's Options now have a Start with Windows check mark, as well as Settings. It now also respects Windows' own switch in Settings > Apps > Startup: if that has turned LaunchToaster off, the check mark shows it off, and turning it on here turns Windows' switch back on.
- **Add from Start keeps your picks while you search.** Apps now have a tick box. Ticks stay when you search for the next app, so finding and adding several works. Before, a new search dropped the apps picked earlier. The Add button shows how many are ticked.
- **Add from Start no longer lists readmes, help files, web links and uninstallers** that Start shows under an app's name.
- **Fixed: an app could be pinned twice.** Pinning an app from Add from Start, or dragging it from the Apps folder, now notices when the same app is already on the shelf as an ordinary shortcut.
- **Safer, more forgiving self-install.**
  - A failed install no longer blocks the next try: the folder is marked as LaunchToaster's before any files are copied, and a folder holding only LaunchToaster's own files is accepted.
  - A copy installed with the setup exe can now be updated with `--install` or `tools\install.ps1`.
  - `--install` on the folder it's already running from no longer claims a folder that holds other files, so `--uninstall` can't remove them. It registers the app and leaves the folder alone.
  - `tools\install.ps1` works when the saved install folder ends in a backslash.
- Builds now include `build-files.txt`, the list of the build's files that the installer checks against.

## 0.9.0

- **Add from Start.** ⋯ > Add from Start… (also in the tray menu, and as Add apps from Start… on a group's right-click menu) lists every app in your Start menu, Store apps included, with their icons. Type to filter, pick one or several, and add them to the shelf or any group. Start's own menu covers the shelf while it's open, so this replaces dragging from Start.
- **Apps dragged from the Apps folder now drop.** Apps dragged out of `shell:AppsFolder` (and other shell items with no file behind them, like Store apps and This PC) used to be turned down, because the shelf only took files. They now become shortcuts, as on the desktop. A drag the shelf still turns down is noted in `diagnostics.log` with what it offered.
- **Safer self-install.** `--install` now refuses a folder that already holds other files, a drive root or a personal folder, because `--uninstall` removes the install folder. `--uninstall` also never removes such a folder. `tools\install.ps1` updates the copy already installed, or installs to `%LOCALAPPDATA%\Programs\LaunchToaster`.
- **Ready for a public repository:** security policy, contributing guide, issue templates, Dependabot, pinned GitHub Actions with read-only CI permissions, and new documentation screenshots made from a demo library.

## 0.8.4

- **Fixed: the shelf could stay drawn over a fullscreen app.** When a fullscreen app opened, the shelf only dropped "always on top", which still left it above every ordinary window, the fullscreen one included. Browsers hid that by bringing their own window back to the front; other apps didn't. The shelf now steps behind the fullscreen window, and an open group closes. Its strip of screen stays reserved the whole time, so maximized and snapped windows still stop at its edge, and it's back on top as soon as the fullscreen app closes or you switch away from it.

## 0.8.3

- **This PC in the Desktop group.** Windows' system desktop icons that you have turned on (This PC, Recycle Bin, Network, Control Panel, your user folder) now head the Desktop group with their Windows icons, so hiding the desktop's icons doesn't lose them. Click to open, as from the desktop. Right-click to pin one to the shelf, or to empty the Recycle Bin (Windows asks first). Choose which ones in Windows: Settings > Personalization > Themes > Desktop icon settings.

## 0.8.2

- **Fixed: hiding the Windows desktop icons didn't work.** LaunchToaster now sends Explorer the same command as the desktop's View > Show desktop icons, waits for Explorer to apply it, and no longer tries a second method that could undo the first.
- **Hide the icons on the Windows desktop** is now a checkbox in Settings > Library, beside the Desktop group. It's also still in the ⋯ menu, tray Options and the Desktop group's right-click menu, now worded so it can't be mistaken for hiding the Desktop group.
- **Folders in the Desktop group open in File Explorer** when clicked, as they would from the desktop. Right-click > Show contents here still browses one in the flyout.

## 0.8.1

- **Fixed: the shelf could freeze after a fullscreen video or game.** While a fullscreen app owns the screen, Windows can report frames as not shown, and WPF could then stop redrawing the shelf for good. The shelf still took clicks but never updated, so it looked frozen. LaunchToaster now checks every second for drawing work stuck in the queue and restarts the drawing when it finds some, usually within 2 seconds.
- `diagnostics.log` now notes fullscreen apps opening and closing, and each time drawing had to be restarted.
- **Fixed: the hovered search, pin or ⋯ button could vanish on a bright wallpaper.** Hovering replaced the button's backing with a faint tint. The tint now lightens the backing instead, so the button stays readable on any background.

## 0.8.0

- **A Desktop group replaces Unsorted.** It shows everything on your desktop, live, including the shared Public desktop: shortcuts, documents, images and folders. Desktop folders open in the flyout like sub-folders ("Desktop › Projects").
  - Drop things on it to put shortcuts on the desktop. Move items from it into other groups to tidy the desktop.
  - "Delete from desktop" sends a file to the Recycle Bin.
  - Shortcuts loose in the library folder, which used to be "Unsorted", now show here too.
  - Turn it off in Settings > Library, or right-click it > Hide the Desktop group.
- **Hide or show desktop icons** from the ⋯ menu, the tray icon's Options, or the Desktop group's right-click menu. It's Windows' own setting, so it sticks and the desktop's View menu can undo it. If Windows won't make the change, LaunchToaster says so instead of failing silently.
- **Reliability:**
  - **Diagnostics log:** `diagnostics.log` notes resource use every 15 minutes, sleep/wake, lock/unlock, display changes and messages shown. It also notes any time the shelf's UI stops responding for more than 5 seconds, so a hang leaves a trail.
  - **Restart from the tray:** tray > Restart LaunchToaster restarts the app in one step.
  - **After sleep or unlock:** the shelf re-places and repaints itself, since transparent windows can stop updating.
  - **Fewer reloads:** saving a document inside a sub-folder no longer reloads the whole shelf (and reopens its flyout) every time.
  - **Tray menu leak fixed:** reopening the tray menu no longer leaves old menu items and their windows behind.

## 0.7.2

- **American English throughout.** The app, docs and changelog now use US spellings: "Windows theme colors", "centered", and "color" in the group icon picker and its screen-reader labels.

## 0.7.1

First public release: 0.7.0 with a test fixed so it passes on GitHub's Windows Server build machines, which don't have Calculator. Nothing in the app changed.

## 0.7.0

The release content (not published on its own).

- **MIT License**, with [third-party notices](THIRD-PARTY-NOTICES.md) for the bundled .NET runtime, plus trademark notes.
- **Setup:** `LaunchToaster-<version>-setup.exe` installs per user, without an admin prompt.
  - It asks a running copy to exit before upgrading, and offers start-at-sign-in (ticked by default).
  - Uninstalling keeps your library and asks before removing settings.
- **Documentation:**
  - A rewritten [README](README.md).
  - A [user guide](docs/USER-GUIDE.md) and a [configuration reference](docs/CONFIGURATION.md) covering every setting, `settings.json` key, file and command-line option. Both are included with the app.
  - New screenshots, rebuilt with `tools\screenshots.ps1`.
- **Build:** `tools\build-installer.ps1` builds the zip, the setup and the checksums in one step, locally or in the release workflow.

## 0.6.9

- **Icons up to 128 px.** The shelf, group and sub-folder icon sizes now go from 16 to 128 px (64 px is still a good everyday size).
  - Settings > Appearance: both sliders go to 128.
  - Right-click a group > Icon size: offers 80, 96, 112 and 128 below the usual sizes.
  - Ctrl+wheel: goes up to 128.
- **Sharp at large sizes.** Above 64 px (allowing for display scaling), icons load at twice the resolution. Smaller sizes keep the lighter bitmaps.
- **When it doesn't fit:** at large sizes the column can be taller than the screen. It scrolls with the mouse wheel, and flyouts scroll inside their own box.

## 0.6.8

- **Sub-folders in groups.** A group can hold folders as well as apps, for things like web links, scratch documents and screenshots. There are two kinds, and both look and open the same way:
  - **A real sub-folder:** right-click a group > **New sub-folder…**. Its files live in your library, inside the group's folder.
  - **A folder link:** right-click a group > **Add a folder link…**, or drop a folder from Explorer onto a group. It shows an existing folder (Screenshots, Downloads…) as it is right now, without moving anything.
- **Opening one:** click a sub-folder and the group's flyout switches to its contents, with "Group › Folder" at the top. Sub-folders inside it open the same way, one level deeper each time. Back (←), Backspace or Esc goes up one level.
- **The list:** one item per row with 16 px icons. Ctrl+wheel resizes the icons for all sub-folders. Folders come first, as in Explorer.
  - **Sorting:** sort by Name, Size, Type or Date (Name by default). Click the current choice again to reverse it. Each folder remembers its own order, and the size, type or date shows at the end of each row.
  - **Live:** new screenshots or saved documents appear while the folder is open.
  - **Large folders:** up to 500 items are listed. For more, "Open in Explorer" is a right-click away.
- **Working with files:** click a file to open it with its usual app. Drag it out to Explorer, a chat or an email as a normal file. Right-click a file for Show in Explorer, Copy path, Add to shelf (pin), Rename, Delete (to the Recycle Bin) and Properties. Right-click a file or an empty spot for New folder and Sort by.
- **Removing:** removing a folder link removes only the link. Deleting a real sub-folder asks first and says how many items go with it to the Recycle Bin.

## 0.6.7

- **Search, pin and ⋯ appear on hover.** In the column, these buttons stay hidden until the cursor rests on the shelf for the handle's hover time (600 ms by default; Settings > Showing and hiding > Hover time). They hide again half a second after the cursor leaves, unless the ⋯ menu is open. Their space is kept, so the icons don't move when they appear. Typing still opens search, and Tab still reaches them. Turn it off in Settings > Layout > Show buttons only on hover.

## 0.6.6

- **Missing apps are found for every kind of shortcut.** A shortcut to an app in Windows' Apps folder (Store apps, and apps dragged out of Start) is now dimmed when the app has been uninstalled. "Remove missing shortcuts" now includes them. Before, only shortcuts that point to a program file were checked.

## 0.6.5

- **Groups open on hover.** Rest the cursor on a group icon and its flyout opens on its own. It stays open while you move around the group and its apps, and closes half a second after the cursor leaves both. Moving to another group icon and resting there switches to that group.
  - **Clicking still works as before.** A clicked group stays open until you click it again, press Esc or click elsewhere. Clicking a hover-opened group, or clicking, dragging or right-clicking anything in it, keeps it open the same way.
  - Turn it off, or change how long the cursor must rest (600 ms by default), in Settings > Layout > Open groups on hover.

## 0.6.4

- **Flyouts open toward the middle of the screen.** A group in the upper half opens downward, its top level with the group's icon. A group in the lower half opens upward, its bottom level with the icon's bottom. Flyouts also stay clear of the taskbar now, so groups near the bottom no longer get clipped.

## 0.6.3

- **Groups open next to the icon you clicked.** The flyout's top-left corner sits level with the group's icon wherever it is in the column. It only moves up as far as it must to stay on screen. Before, a lower group could still open at the top of the shelf.
- **Choose any app's icon.** Right-click an app > Change icon… You can pick from your icon packs, every icon inside the app's own program file, the icons that come with Windows, or any .ico, .png, .exe, .dll or .icl file. Nothing about the app or its shortcut changes. "Automatic" or "Use its own icon" undoes it.
- **Icon packs.** Settings > Icon packs takes folders of .ico and .png icons and lists them in priority order.
  - **Automatic matching:** an icon named after an app ("Firefox.ico", "visual-studio-code.png") is used for it, matched on the app's name or its program's name. Spaces, capitals and punctuation don't matter. A hand-picked icon still wins. Turn matching off to only pick by hand.
  - **Stardock IconPackager:** "Import package…" unpacks an IconPackager **.ip** package or any **.zip** of icons into its own folder.
  - **Limit:** newer **.iconpackage** themes use Stardock's own format. Export one as a .ip from IconPackager first (right-click the package > Zip package).
- Fixed a crash when Windows closes LaunchToaster (for example at sign-out) while the shelf is hidden in summoned mode.

## 0.6.2

- **Group tiles follow the Windows theme.** With Windows theme colors, groups without a color of their own use shades of your accent, from the mid shade at the top of the shelf to the deep shade at the bottom. They recolor when you change the Windows accent. Under the other themes, tiles keep the distinct multi-color palette.
- The icon picker offers your accent's shades first, then the other colors. A color you pick for a group always wins.

## 0.6.1

- **Windows theme colors (new default).** The shelf, flyouts and search use the Start menu's palette: the dark accent shade behind, white text, the light accent for highlights. Pick it, or Light, Dark or Same as Windows, in Settings > Appearance > Theme.
- A group's flyout now opens with its top-left corner level with the icon you clicked, instead of centered on it.
- Search no longer opens when the shelf is shown. It opens when you start typing, click the magnifier, or choose Search from the tray. It closes on its own after 10 quiet seconds, or when you press Enter.

## 0.6.0

- **Renamed to LaunchToaster** (formerly EdgeShelf). On first start, settings, launch history and logs are copied from `%APPDATA%\EdgeShelf` to `%APPDATA%\LaunchToaster`. The old folder is kept as a backup. A library still at `Documents\EdgeShelf Library` is renamed to `Documents\LaunchToaster Library`.
- **Self-installer.** `LaunchToaster.exe --install <folder>` copies the app, adds a Start menu entry, and registers it under Settings > Apps with an Uninstall button. Use `--uninstall` to remove it; your library and settings are kept. `tools\install.ps1` builds the app and installs it.
- **Tray launcher.** Right-click the tray icon for your pinned apps and every group, each a submenu of its apps with their icons. The options are under "Options".
- **Icon sizes from 16 to 64 px, set separately:**
  - **Shelf icons**: the pinned apps and group icons in the column.
  - **Icons in groups**: the default inside every group.
  - **Each group's own size**: right-click the group > Icon size in this group.
  - Ctrl+wheel resizes whatever is under the cursor.
- **Per-group layout.** Right-click a group > Show apps as > Icons, Icons with names, or List (one app per row with its name).
- **Adding apps to the shelf:**
  - Right-click any app > **Add to shelf (pin)**. The app also stays in its group.
  - Drop an app or any file onto the column.
  - Use ⋯ or the tray menu > **Add app to shelf…** to pick a program.
  - **Remove from shelf** unpins it.

## 0.5.0

- **Column layout (new default).** The shelf is one icon wide: pinned apps, then group icons, centered on the edge at the handle's height. Search sits on top, and the mode and menu buttons at the bottom.
  - Clicking a group opens its apps in a flyout beside the column. Click an app to launch it. Click the group again, press Esc or click elsewhere to close the flyout.
  - Search (click the magnifier or just start typing) opens in the same flyout.
  - The flyout is up to five icons wide and scrolls if a group is very large.
- The previous grid is still available: Settings > Layout > **Panel**.

## 0.4.0

- **Groups are icons.** Each group is one colored tile with a symbol from the Windows icon font, chosen from the group's name (Development {}, Games, Graphics, Internet, System and so on). Groups never share a color, and the name shows on hover.
  - Right-click a group > **Change icon…** to pick a symbol and color, or to show a preview of the group's apps instead.
- **No headings or wasted space.**
  - The "Pinned" and "Groups" headings are gone. Pinned apps sit at the top, separated by a thin line, and disappear when there are none.
  - Recent is now a group (clock icon).
  - Tiles are packed tighter: a 160 px shelf fits three columns of 44 px icons.
- **Names under icons are off by default** and appear on hover. Turn them on in Settings > Appearance.
- **No panel behind the icons by default**, so the icons float on your desktop. Settings > Appearance > Background offers See-through and Solid.
- **Search collapses to a magnifier button.** It opens when you click it or just start typing.

## 0.3.0

- **Groups are folders.** The home view shows Pinned and Recent, then one folder tile per group with a mini preview of its first nine icons. Click a folder (or press Enter on it) to open it full-size. Back, Esc, Backspace or Alt+Left returns. A large library no longer fills the whole shelf.
- **Folder drag and drop.**
  - Drop an app or a file on a folder tile to file it there.
  - Drag folder tiles to reorder them.
  - While dragging an app inside an open folder, hover the back bar to return to the groups and drop it in another one.
- **Search covers every group**, showing one ranked list of results.
- **Double-tap Ctrl** shows or hides the shelf. The key-combination shortcut is now optional and off by default.
- **Edge handle.** Summoned mode now uses a small handle on the screen edge instead of the whole edge:
  - Rest the cursor on it to peek at the shelf (it hides when the cursor leaves).
  - Click it to open the shelf.
  - Drag it to move it along the edge.
  - It hides over fullscreen apps.
- **Faster with big libraries.** Icons load as folders open instead of all at once.
- Fixed menus showing boxes instead of text when opened from the ⋯ button.

## 0.2.0

- **Settings window.** Every option is now in one place: placement, monitor, width, the hotkey (press the combination you want to set it), edge-hover delay, theme, icon size, Recent, library folder and starting with Windows.
- **Import wizard.** Scan your desktop, Start menu and Store apps, review and re-section what was found, then import or undo. It opens automatically on first run when the library is empty.
- **Reordering.**
  - Drag apps to reorder them within a section, with a marker showing where they'll land.
  - Drag section headers to reorder sections.
  - "Sort A to Z" returns a section to alphabetical order.
- **Keyboard and accessibility.**
  - Arrow keys move between apps, Enter launches, Shift+F10 opens an app's menu, and Down from the search box jumps into the results.
  - Apps and section headers are real buttons, so screen readers can name them.
- **Recent section** (optional) and search ranking based on how often you launch an app.
- **Search.** Initials match ("vs" → Visual Studio), and the match Enter will launch is highlighted.
- **Missing apps.** Shortcuts whose app was uninstalled are dimmed, and you can remove them all at once.
- **Windows integration.**
  - Follows the Windows accent color, and you can choose light or dark instead of following Windows.
  - Re-docks after Explorer restarts.
  - Exits cleanly when you sign out or when an installer closes it.
- **Right-click menu.** Pin, Properties, and "Move to > New section…" for apps.
- **Installer and portable zip** that include the .NET runtime.

## 0.1.0

- First version: a docked or summoned vertical shelf, sections from folders, adjustable icon size, search, drag and drop, and the `launchtoaster-organize` command-line importer.
