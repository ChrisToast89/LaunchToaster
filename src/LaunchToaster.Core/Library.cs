namespace LaunchToaster.Core;

public sealed record ShelfItem(string Name, string Path);

public sealed class ShelfSection
{
    public required string Name { get; init; }

    /// <summary>The folder that holds this section's shortcuts.</summary>
    public required string Path { get; init; }

    /// <summary>True for the virtual section that shows files sitting directly in the library root.</summary>
    public bool IsRoot { get; init; }

    /// <summary>The Desktop group: what's on your desktop (yours and the shared one), shown live.</summary>
    public bool IsDesktop { get; init; }

    /// <summary>
    /// Other folders whose files this section also shows (the shared Public desktop, and the
    /// library's own loose files, for the Desktop group). <see cref="Path"/> is where new things go.
    /// </summary>
    public List<string> ExtraFolders { get; init; } = new();

    public List<ShelfItem> Items { get; } = new();
}

/// <summary>
/// The library is a plain folder tree: each top-level subfolder is a section, each shortcut
/// inside it is an app. With the Desktop group on, it shows your desktop's files and folders, plus
/// any files placed directly in the library root; otherwise those loose files form "Unsorted".
/// </summary>
public static class Library
{
    public const string PinnedName = "Pinned";
    public const string UnsortedName = "Unsorted";
    public const string DesktopName = "Desktop";

    /// <summary>Your desktop folder, then the shared Public one (when they exist).</summary>
    public static IReadOnlyList<string> DesktopFolders() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        }
        .Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    static readonly HashSet<string> ItemExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".exe", ".appref-ms",
    };

    public static bool IsItemFile(string path) =>
        ItemExtensions.Contains(System.IO.Path.GetExtension(path)) &&
        (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System)) == 0;

    public static void EnsureExists(string root)
    {
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(System.IO.Path.Combine(root, PinnedName));
    }

    public static List<ShelfSection> Load(ShelfSettings settings)
    {
        var desktop = settings.ShowDesktopGroup ? settings.DesktopFoldersOverride ?? DesktopFolders() : null;
        var system = desktop != null ? settings.DesktopShellItemsOverride ?? DesktopShellItems.Shown() : null;
        var sections = Load(settings.LibraryPath, settings.SectionOrder, desktop, system);
        foreach (var s in sections)
        {
            var ordered = ApplyOrder(s.Items, settings.GetItemOrder(s.IsRoot ? UnsortedName : s.Name));
            s.Items.Clear();
            s.Items.AddRange(ordered);
        }
        return sections;
    }

    /// <summary>Items named in <paramref name="order"/> (by file name) come first in that order; the rest keep their order after them.</summary>
    public static List<ShelfItem> ApplyOrder(IEnumerable<ShelfItem> items, IReadOnlyList<string> order)
    {
        var list = items.ToList();
        if (order.Count == 0) return list;
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < order.Count; i++) rank.TryAdd(order[i], i);
        return list
            .Select((item, index) => (item, index, r: rank.TryGetValue(System.IO.Path.GetFileName(item.Path), out var v) ? v : int.MaxValue))
            .OrderBy(x => x.r).ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();
    }

    /// <summary>
    /// True when a shortcut points at a local file or folder that no longer exists, or at an app
    /// that is no longer in the Apps folder (typically an uninstalled app). Network paths and other
    /// shell-only targets are never reported, to avoid stalls and false alarms.
    /// </summary>
    public static bool IsBroken(string itemPath)
    {
        var ext = System.IO.Path.GetExtension(itemPath);
        if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
        var (target, _) = ShellLink.ReadTarget(itemPath);
        if (string.IsNullOrWhiteSpace(target))
            return ShellLink.ReadAppId(itemPath) is { } appId && !ShellLink.AppInstalled(appId);
        if (target.StartsWith(@"\\") || target.Length < 3 || target[1] != ':') return false;
        try
        {
            var drive = new DriveInfo(target[..1]);
            if (drive.DriveType is DriveType.Network or DriveType.NoRootDirectory or DriveType.Removable or DriveType.CDRom || !drive.IsReady)
                return false;
        }
        catch { return false; }
        return !File.Exists(target) && !Directory.Exists(target);
    }

    /// <param name="desktop">The desktop folders to show as the Desktop group (yours first), or null for no Desktop group.</param>
    /// <param name="systemItems">Windows' system desktop icons (This PC and so on) to list first in the Desktop group.</param>
    public static List<ShelfSection> Load(string root, IReadOnlyList<string> order, IReadOnlyList<string>? desktop = null,
                                          IReadOnlyList<ShelfItem>? systemItems = null)
    {
        EnsureExists(root);
        var sections = new List<ShelfSection>();

        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var info = new DirectoryInfo(dir);
            if (info.Name.StartsWith('.') || (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                continue;
            var section = new ShelfSection { Name = info.Name, Path = dir };
            section.Items.AddRange(ReadItems(dir, folders: true));
            sections.Add(section);
        }

        var loose = ReadItems(root).ToList();
        if (desktop is { Count: > 0 })
        {
            // A library group that happens to be called "Desktop" keeps its name; this one steps aside.
            var name = sections.Any(s => s.Name.Equals(DesktopName, StringComparison.OrdinalIgnoreCase)) ? "Windows desktop" : DesktopName;
            var group = new ShelfSection
            {
                Name = name,
                Path = desktop[0],
                IsDesktop = true,
                ExtraFolders = desktop.Skip(1).Append(root).ToList(),
            };
            var items = desktop.SelectMany(ReadDesktop).Concat(loose);
            // As on the desktop itself, This PC and the other system icons come first.
            group.Items.AddRange(systemItems ?? []);
            group.Items.AddRange(items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase));
            sections.Add(group);
        }
        else if (loose.Count > 0)
        {
            var unsorted = new ShelfSection { Name = UnsortedName, Path = root, IsRoot = true };
            unsorted.Items.AddRange(loose);
            sections.Add(unsorted);
        }

        return Sort(sections, order);
    }

    /// <summary>
    /// Everything visible on a desktop: shortcuts (shown without their extension), other files (with
    /// it), and folders, which open like sub-folders. Hidden and system files such as desktop.ini are left out.
    /// </summary>
    public static IEnumerable<ShelfItem> ReadDesktop(string dir)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        IEnumerable<FileSystemInfo> entries;
        try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options).ToList(); }
        catch (Exception) { yield break; }
        foreach (var e in entries)
        {
            if (e is DirectoryInfo) yield return new ShelfItem(e.Name, e.FullName);
            else yield return new ShelfItem(ItemExtensions.Contains(e.Extension) ? System.IO.Path.GetFileNameWithoutExtension(e.Name) : e.Name, e.FullName);
        }
    }

    /// <param name="folders">Also list the folders inside (a group's sub-folders).</param>
    static IEnumerable<ShelfItem> ReadItems(string dir, bool folders = false)
    {
        var files = Directory.EnumerateFiles(dir)
            .Where(IsItemFile)
            .Select(f => new ShelfItem(System.IO.Path.GetFileNameWithoutExtension(f), f));
        if (folders)
            files = files.Concat(Directory.EnumerateDirectories(dir)
                .Where(IsSubFolder)
                .Select(d => new ShelfItem(System.IO.Path.GetFileName(d), d)));
        return files.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    static bool IsSubFolder(string dir)
    {
        var info = new DirectoryInfo(dir);
        return !info.Name.StartsWith('.') && (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;
    }

    /// <summary>Shortcut-type files whose icon can come from an icon pack or a hand-picked icon.</summary>
    public static bool IsItemExtension(string path) => ItemExtensions.Contains(System.IO.Path.GetExtension(path));

    /// <summary>Pinned first, then the user's saved order, then alphabetical, then Desktop, Unsorted (root) last.</summary>
    public static List<ShelfSection> Sort(IEnumerable<ShelfSection> sections, IReadOnlyList<string> order)
    {
        int Rank(ShelfSection s)
        {
            if (s.IsRoot) return int.MaxValue;
            if (!s.IsDesktop && string.Equals(s.Name, PinnedName, StringComparison.OrdinalIgnoreCase)) return -1;
            for (int i = 0; i < order.Count; i++)
                if (string.Equals(order[i], s.Name, StringComparison.OrdinalIgnoreCase)) return i;
            return s.IsDesktop ? int.MaxValue - 1 : int.MaxValue - 2;
        }

        return sections
            .OrderBy(Rank)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Returns a path in <paramref name="dir"/> for <paramref name="fileName"/> that doesn't exist yet ("Name (2).lnk").</summary>
    public static string UniquePath(string dir, string fileName)
    {
        var candidate = System.IO.Path.Combine(dir, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        var stem = System.IO.Path.GetFileNameWithoutExtension(fileName);
        var ext = System.IO.Path.GetExtension(fileName);
        for (int n = 2; ; n++)
        {
            candidate = System.IO.Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    /// <summary>Strips characters Windows doesn't allow in file names.</summary>
    public static string SafeFileName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "App" : clean;
    }

    /// <summary>
    /// Adds a dropped file or folder to a section: shortcuts are copied as-is, anything else
    /// (an .exe, a document, a folder) gets a new shortcut pointing at it. Apps from Start
    /// (<c>shell:AppsFolder\{app ID}</c>) and system items (<c>::{CLSID}</c>) get a shortcut to the
    /// shell item.
    /// </summary>
    public static string AddToSection(string sectionDir, string source)
    {
        if (DesktopShellItems.IsShellPath(source) || source.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            // A shortcut to the shell item itself, as Windows makes when you drag one to the desktop.
            var itemName = (DesktopShellItems.IsShellPath(source) ? DesktopShellItems.KnownName(source[2..]) : null)
                       ?? ShellLink.DisplayNameOf(source) ?? "App";
            var shellLink = UniquePath(sectionDir, SafeFileName(itemName) + ".lnk");
            ShellLink.CreateFromParsingName(shellLink, source);
            return shellLink;
        }
        var ext = System.IO.Path.GetExtension(source);
        if (File.Exists(source) && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                                    ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ||
                                    ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase)))
        {
            var dest = UniquePath(sectionDir, System.IO.Path.GetFileName(source));
            File.Copy(source, dest);
            return dest;
        }

        var name = Directory.Exists(source)
            ? new DirectoryInfo(source).Name
            : System.IO.Path.GetFileNameWithoutExtension(source);
        var link = UniquePath(sectionDir, SafeFileName(name) + ".lnk");
        ShellLink.Create(link, source);
        return link;
    }

    /// <summary>Moves an item's file into another section folder, keeping its name unique.</summary>
    public static string MoveToSection(string itemPath, string sectionDir)
    {
        if (string.Equals(System.IO.Path.GetDirectoryName(itemPath), sectionDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return itemPath;
        var dest = UniquePath(sectionDir, System.IO.Path.GetFileName(itemPath));
        if (Directory.Exists(itemPath)) Directory.Move(itemPath, dest);   // a sub-folder moves with everything in it
        else File.Move(itemPath, dest);
        return dest;
    }
}
