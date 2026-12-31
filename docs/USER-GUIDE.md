# LaunchToaster user guide

LaunchToaster is a narrow column of icons on the left or right edge of your screen. It sits beside
the Start menu and taskbar and doesn't replace them. Your apps live in **groups**, and each group is
one icon in the column. Open a group and its apps appear in a **flyout** beside the column.

For every setting and file, see the [configuration reference](CONFIGURATION.md).

- [The shelf at a glance](#the-shelf-at-a-glance)
- [Getting your apps in](#getting-your-apps-in)
- [Opening groups and launching apps](#opening-groups-and-launching-apps)
- [Searching](#searching)
- [Organizing](#organizing)
- [Sub-folders: links, documents and screenshots](#sub-folders-links-documents-and-screenshots)
- [Your desktop](#your-desktop)
- [Icons](#icons)
- [Showing and hiding the shelf](#showing-and-hiding-the-shelf)
- [The tray icon](#the-tray-icon)
- [Keyboard](#keyboard)
- [Missing apps](#missing-apps)
- [The Panel layout](#the-panel-layout)
- [Troubleshooting](#troubleshooting)

## The shelf at a glance

<img src="screenshots/column-windows.png" width="360" alt="The LaunchToaster column on the left edge with four pinned apps, a row of blue group tiles, and the Office group open in a flyout">

From top to bottom, the column holds:

1. **Search** (the magnifier).
2. **Pinned apps**: the apps you use most, always in view.
3. A thin divider.
4. **Groups**: one colored tile per group. Hover over a tile to see its name.
5. **Pin and ⋯**: switch between docked and summoned, and open the menu (Settings, Import, New group and more).

Search, pin and ⋯ stay hidden until the cursor rests on the shelf for a moment, so the column is just
your icons. You can turn that off in Settings > Layout > **Show buttons only on hover**.

With the default **Windows theme colors**, the flyouts and group tiles use your Windows accent
color, like the Start menu. Settings > Appearance > Theme also offers Light, Dark and Same as Windows.

## Getting your apps in

The first time it runs, LaunchToaster offers to **import your apps**. It scans your desktop, your Start
menu and the Windows Apps folder (Store apps such as Calculator and Settings), then suggests a group
for each app. You review the list and change any group before anything happens.

How each source is handled:

- **Desktop shortcuts are moved** into LaunchToaster, which tidies the desktop.
- **Start menu shortcuts are copied.** The Start menu itself never changes.
- **Store and system apps** get new shortcuts.
- Uninstallers, readmes and web links are left out.

To bring everything back, use Import apps > **Undo last import**.

To run the import again later, use ⋯ > Import apps…, or Settings > Library > Import apps…

Other ways to add an app:

- **⋯ > Add from Start…** lists every app in your Start menu, Store apps included. Type to find
  one and tick it (click the row, or press Space). Ticks stay when you search again, so you can
  find and tick several. Choose the shelf or a group, and click **Add**. Double-click adds one
  app right away. Apps already on the shelf aren't pinned twice. A group's right-click menu has **Add apps from Start…**, which adds straight to it. The
  tray icon has it too.
- Drop a program, shortcut, file or folder onto a group tile or into an open group.
- Drop it onto the column to pin it.
- Drag apps out of the Apps folder: press Win+R, type `shell:AppsFolder` and press Enter, then drag
  any app onto the shelf. (Start's own menu covers the shelf while it's open, so you can't drag
  straight from Start. Add from Start… does the same job.)
- Use ⋯ > **Add app to shelf…** to pick a program.
- Right-click an app > **Add to shelf (pin)**. It stays in its group too.

![Add apps from Start, with Calculator and Camera picked and the Media group chosen](screenshots/add-from-start.png)

## Opening groups and launching apps

- **Click a group** to open it. It stays open until you click the group again, press Esc or click
  elsewhere.
- **Rest the cursor on a group** to open it without clicking. It closes about half a second after the
  cursor leaves both the group and its flyout. Clicking the group, or using anything inside the
  flyout, keeps it open. While a hover-opened group is showing, resting on another group switches to
  that group.
- **Click an app** to launch it. In summoned mode the shelf then hides.
- **Ctrl+Shift+click** an app, or right-click it > **Run as administrator**, to run it elevated.

Flyouts open beside the group you used. For a group in the top half of the screen, the flyout drops
down from the top of the group's tile. For one in the bottom half, it rises from the bottom of the
tile. Flyouts never go under the taskbar.

## Searching

<img src="screenshots/search.png" width="360" alt="Search results for 'libre' in a flyout, with the best match highlighted">

Start typing anywhere on the shelf, or click the magnifier.

- Results come from every group and are ranked by how well they match and how often you use the app.
- Initials work: `vs` finds Visual Studio.
- **Enter** launches the highlighted best match. **Down** moves into the results.
- Search closes on its own after 10 quiet seconds, or when you press Enter or Esc.

## Organizing

Your library is an ordinary folder of shortcuts (see [Where things live](CONFIGURATION.md#files-and-folders)).
Everything below can also be done in Explorer, and the shelf updates as you go.

| To | Do this |
|---|---|
| Move an app to another group | Drag it onto the group's tile, or right-click > Move to |
| Reorder apps in a group | Drag them; a bar shows where the app will land. Right-click the group > Sort A to Z resets the order |
| Reorder groups | Drag a group tile, or right-click it > Move up / Move down |
| Create a group | ⋯ > New group…, or right-click a group > New section… |
| Rename or delete a group | Right-click it > Rename… / Delete section (only when it's empty) |
| Rename an app | Right-click it > Rename… |
| Remove an app | Right-click it > Remove from shelf. The shortcut goes to the Recycle Bin; the app itself is untouched |
| Change how a group shows its apps | Right-click it > Show apps as > Icons, Icons with names, or List |

## Sub-folders: links, documents and screenshots

A group can hold folders as well as apps. Use them for web links, scratch documents, screenshots, or
anything else you want one click away.

<p>
  <img src="screenshots/subfolder.png" width="330" alt="The Office group's Screens folder link, open as a list sorted newest first with dates on the right">
  <img src="screenshots/subfolder-scratch.png" width="330" alt="A real sub-folder named Scratch, sorted by size, in the light theme">
</p>

**Two kinds, which look and work the same:**

- **A real sub-folder.** Right-click a group > **New sub-folder…**. Its files live in your library,
  inside the group's folder.
- **A folder link.** Right-click a group > **Add a folder link…**, or drop a folder from Explorer onto a
  group. It shows an existing folder, such as Screenshots or Downloads, exactly as it is right now,
  and moves nothing.

**Browsing:**

- Click a sub-folder and the flyout shows its contents, titled like **Office › Screens**. Folders inside
  open the same way, one level deeper each time.
- **←**, **Backspace** or **Esc** goes up one level.
- The list updates while it's open: new screenshots and saved documents appear on their own.

**Sorting:** the bar under the title sorts by **Name**, **Size**, **Type** or **Date**, by name to begin
with. Click the current choice again to reverse it (↑ / ↓). Date and size start newest and largest
first. Each folder remembers its own order. The value you sort by shows at the end of each row.
Folders always come first, as in Explorer.

**Files:**

- **Click** a file to open it with its usual app.
- **Drag** a file out to Explorer, an email or a chat. It goes as the file itself.
- **Right-click** a file for Open, Show in Explorer, Copy path, Add to shelf (pin), Rename…, Delete
  and Properties. Delete sends it to the Recycle Bin.
- **Right-click** a file or an empty spot for **New folder…** and **Sort by**.

**Removing:** removing a folder link removes only the link. Deleting a real sub-folder asks first and
tells you how many items go to the Recycle Bin with it.

**Limits:** a sub-folder lists up to 500 items; use **Open in Explorer** for the rest. Search finds
sub-folders by name but doesn't look inside them.

## Your desktop

The **Desktop** group (the monitor tile, last in the column unless you move it) shows what's on your
desktop, live: shortcuts, documents, images, anything. It includes the shared Public desktop.
Windows' system icons that you have turned on come first: **This PC**, the **Recycle Bin**,
**Network**, **Control Panel** and your user folder. Choose which in Windows: Settings >
Personalization > Themes > Desktop icon settings.

- **Clicking** a file opens it with its usual app. Clicking a folder opens it in File Explorer, as it
  would from the desktop. To browse a folder in the flyout instead, right-click it > **Show contents
  here** (titled **Desktop › Projects**).
- **This PC and the other system icons** open as they do from the desktop. Right-click one to pin it
  to the shelf, or the Recycle Bin to empty it (Windows asks first). They aren't files, so they can't
  be renamed, moved or deleted.
- **Searching** finds desktop items too.
- **Dropping** a program or file on the Desktop tile puts a shortcut on your desktop.
- **Moving** an item from the Desktop group to another group moves the actual file off the desktop and
  into your library, which is a quick way to tidy up.
- **Right-click > Delete from desktop** sends the real file to the Recycle Bin.
- **Shortcuts sitting loose in your library folder** (what used to be the "Unsorted" group) appear
  here too. Move them into proper groups whenever you like.

**A clear desktop.** Pair the Desktop group with **Hide the icons on the Windows desktop**, in
Settings > Library. It's also in the ⋯ menu, the tray icon's Options and the Desktop group's
right-click menu. It flips Windows' own setting (right-click the desktop > View > Show desktop
icons), so it sticks and either place can undo it. Nothing on the desktop is moved or deleted: the
Desktop group keeps showing everything while the desktop itself stays clean.

To turn the Desktop group off: right-click it > **Hide the Desktop group**, or Settings > Library.

## Icons

**Sizes.** Every size runs from 16 to 128 px, and 64 px suits most screens:

- **Shelf icons** (pinned apps and group tiles): Settings > Appearance, or Ctrl+wheel over the column.
- **Icons in groups**: Settings > Appearance, or Ctrl+Shift+wheel over an open group to change all
  groups at once.
- **One group's own size**: right-click the group > Icon size in this group, or Ctrl+wheel over its
  open flyout.
- **Sub-folder lists**: Ctrl+wheel over an open sub-folder.

**A group's tile.** Right-click a group > **Change icon…** to pick a symbol and a color. **Show apps on
the tile** turns the tile into a small preview of the group's first nine apps instead.

<img src="screenshots/app-icon-picker.png" width="480" alt="The app icon picker for Firefox, showing the 15 icons inside firefox.exe">

**An app's icon.** Right-click an app > **Change icon…** to choose from:

- your icon packs,
- every icon inside the app's own program file,
- the icons that come with Windows,
- or **Browse…** for any .ico, .png, .exe, .dll or .icl file.

The app and its shortcut aren't changed. **Automatic** or **Use its own icon** undoes your choice.

**Icon packs.** Settings > Icon packs takes folders of .ico and .png icons, in priority order:

- An icon named after an app, such as `Firefox.ico` or `visual-studio-code.png`, is used for that app
  automatically. Spaces, capitals and punctuation don't matter.
- A hand-picked icon always wins. Turn automatic matching off to pick only by hand.
- **Import package…** unpacks a Stardock IconPackager **.ip** package, or any **.zip** of icons, into a
  pack of its own.
- Newer `.iconpackage` themes use Stardock's own format. Export one as a .ip from IconPackager first:
  right-click the package > Zip package.

## Showing and hiding the shelf

LaunchToaster has two modes. Switch with the pin button, the tray menu or Settings > Placement.

- **Docked** (the default): the shelf reserves its strip of the screen the way the taskbar does, so
  maximized windows stop at its edge.
- **Summoned**: the shelf stays hidden until you call it. It hides again when you click elsewhere,
  press Esc, or launch an app. Ways to call it:
  - **Double-tap Ctrl.**
  - **The edge handle:** a small bar on the screen edge.
    - Rest the cursor on it to **peek**. The shelf hides again when the cursor leaves.
    - Click it to open the shelf properly.
    - Drag it to move it along the edge.
    - It hides over fullscreen games and videos.
  - **A key shortcut** of your choice (Settings > Showing and hiding).
  - **The tray icon.**

The shelf can sit on the left or right edge of any monitor (Settings > Placement).

## The tray icon

Right-click LaunchToaster's tray icon for a launcher menu:

- your pinned apps,
- every group as a submenu of its apps, with their icons,
- **Show shelf**, **Search…**, **Add from Start…** and **Add app to shelf…**,
- **Options**: docked or summoned, screen edge, Start with Windows, Import apps…, Open library
  folder, Hide/Show desktop icons, Settings…
- **Restart LaunchToaster**: closes and reopens it, handy if the shelf ever stops responding,
- **Exit**.

## Keyboard

| Key | Does |
|---|---|
| Double-tap Ctrl | Show or hide the shelf |
| Just type | Search |
| Enter | Launch the highlighted app, or open the focused group or file |
| Arrow keys | Move between icons |
| Shift+F10 or the Menu key | Open the focused item's right-click menu |
| Ctrl+Shift+Enter | Run the focused app as administrator |
| Esc | Up one sub-folder level, then close the flyout, then hide a summoned shelf |
| Backspace or Alt+Left | Up one sub-folder level, or close the group |

Screen readers announce every app, group and button by name.

## Missing apps

A shortcut whose app has been uninstalled is shown **dimmed**. This works for ordinary programs and
for Store-style apps. To clear them all at once, use ⋯ > **Remove N missing shortcuts…** or Settings >
Library. It lists them first and sends the shortcuts to the Recycle Bin.

## The Panel layout

Settings > Layout > **Panel** swaps the column for a wider grid. In the grid, groups open in place
with a back bar, and you set the width yourself. Hover-opening, sub-folder browsing and hidden buttons
work in the Column layout only. In Panel, a sub-folder opens in Explorer.

## Troubleshooting

- **The shelf doesn't appear:** look for the tray icon, or press Ctrl twice quickly. In summoned mode,
  rest the cursor on the edge handle.
- **Windows jump when the shelf docks:** this is how docking works, the same as the taskbar. Switch
  to Summoned if you'd rather it took no space.
- **An icon looks wrong or old:** right-click the app > Change icon… > Automatic. Settings > Icon packs
  > uncheck automatic matching rules out a pack match.
- **"Windows protected your PC" when installing:** the installer isn't code-signed yet. Click
  **More info > Run anyway** if you got it from the project's releases.
- **The shelf stops responding:** right-click the tray icon > **Restart LaunchToaster**. Then look in
  `diagnostics.log` (below): it records when the shelf stopped answering and what it was using at
  the time. A shelf that stops redrawing after a fullscreen game or video now recovers by itself
  within a couple of seconds, and the log notes it.
- **Something won't drop onto the shelf:** the shelf notes what a turned-down drag offered in
  `diagnostics.log`. Mention that line if you report it.
- **Hiding the Windows desktop icons does nothing:** if Explorer doesn't make the change,
  LaunchToaster tells you. Use right-click the desktop > View > Show desktop icons instead.
- **Logs:** Settings > *Settings and logs folder* opens `%APPDATA%\LaunchToaster`:
  - `diagnostics.log` notes resource use every 15 minutes, sleep and wake, lock and unlock, display
    changes, fullscreen apps opening and closing, messages shown, any time the shelf's UI stopped
    responding for more than 5 seconds, and any time its drawing stalled and was restarted.
  - `error.log` has the details of any error LaunchToaster recovered from.
  - Neither leaves your PC.
