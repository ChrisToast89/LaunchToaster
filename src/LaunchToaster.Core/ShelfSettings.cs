using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaunchToaster.Core;

public enum DockMode { Docked, Summoned }

public enum DockEdge { Left, Right }

/// <summary>Windows: the colors of the current Windows theme (the Start menu's accent shades).</summary>
public enum ThemeChoice { System, Light, Dark, Windows }

/// <summary>
/// Column: one narrow vertical stack (pinned apps, then group icons) with each group opening in a
/// flyout beside it. Panel: a wider grid where groups open in place.
/// </summary>
public enum ShelfLayout { Column, Panel }

/// <summary>What sits behind the icons: nothing (icons float on the desktop), a see-through panel, or a solid one.</summary>
public enum PanelBackground { None, Translucent, Solid }

/// <summary>How a group's folder tile looks.</summary>
public sealed class GroupStyle
{
    /// <summary>Icon-font glyph as hex, e.g. "E943". Null = picked from the group's name.</summary>
    public string? Glyph { get; set; }

    /// <summary>Tile color as #RRGGBB. Null = picked from the group's name.</summary>
    public string? Color { get; set; }

    /// <summary>Show a 3×3 preview of the group's apps instead of a glyph.</summary>
    public bool Preview { get; set; }

    /// <summary>How the group's apps are shown when it's open. Null = follow "Show names under icons".</summary>
    public GroupView? View { get; set; }
}

/// <summary>How an open group shows its apps.</summary>
public enum GroupView
{
    /// <summary>Just icons; names on hover.</summary>
    Icons,
    /// <summary>Icons with their names underneath.</summary>
    NamedIcons,
    /// <summary>One app per row: icon, then name.</summary>
    List,
}

/// <summary>User settings, stored as JSON in %APPDATA%\LaunchToaster\settings.json.</summary>
public sealed class ShelfSettings
{
    public const double MinIconSize = 16;
    public const double MaxIconSize = 128;
    public const double MinWidth = 160;
    public const double MaxWidth = 900;

    /// <summary>Folder whose subfolders are the shelf's sections.</summary>
    public string LibraryPath { get; set; } = DefaultLibraryPath;

    public DockMode Mode { get; set; } = DockMode.Docked;

    public DockEdge Edge { get; set; } = DockEdge.Left;

    /// <summary>Monitor device name (e.g. \\.\DISPLAY1). Null or missing = primary monitor.</summary>
    public string? Monitor { get; set; }

    /// <summary>Panel width in device-independent pixels.</summary>
    public double Width { get; set; } = 280;

    /// <summary>Global icon size in device-independent pixels.</summary>
    public double IconSize { get; set; } = 44;
    
    /// <summary>Size of the icons on the shelf itself (pinned apps and group icons). 0 = same as IconSize.</summary>
    public double ShelfIconSize { get; set; }

    /// <summary>Per-section icon size overrides, keyed by section name.</summary>
    public Dictionary<string, double> SectionIconSizes { get; set; } = new();

    /// <summary>Preferred section order. Sections not listed sort alphabetically after these.</summary>
    public List<string> SectionOrder { get; set; } = new();

    public List<string> CollapsedSections { get; set; } = new();

    /// <summary>Optional key-combination hotkey, e.g. "Ctrl+Alt+Space". Empty = none.</summary>
    public string HotKey { get; set; } = "";

    /// <summary>Tapping Ctrl twice quickly shows or hides the shelf.</summary>
    public bool DoubleTapCtrl { get; set; } = true;

    /// <summary>In summoned mode, show a small handle on the screen edge: hover to peek, click to open.</summary>
    public bool ShowHandle { get; set; } = true;

    /// <summary>How long the cursor must rest on the handle before the shelf peeks out.</summary>
    public int HandleHoverMs { get; set; } = 600;

    /// <summary>Handle position along the edge: 0 = top of the screen, 1 = bottom.</summary>
    public double HandleOffset { get; set; } = 0.5;

    /// <summary>In summoned mode, hide the shelf after launching an app.</summary>
    public bool HideAfterLaunch { get; set; } = true;

    public ThemeChoice Theme { get; set; } = ThemeChoice.Windows;

    public PanelBackground Background { get; set; } = PanelBackground.None;

    public ShelfLayout Layout { get; set; } = ShelfLayout.Column;

    /// <summary>Most icons per row in a group's flyout (Column layout).</summary>
    public int FlyoutColumns { get; set; } = 5;

    /// <summary>Column layout: resting the cursor on a group opens it until the cursor moves away; a click keeps it open.</summary>
    public bool HoverOpenGroups { get; set; } = true;

    /// <summary>How long the cursor must rest on a group before it opens.</summary>
    public int GroupHoverMs { get; set; } = 600;

    /// <summary>Column layout: the search, mode and menu buttons stay hidden until the cursor rests on the shelf (for the handle's hover time).</summary>
    public bool HoverShowsButtons { get; set; } = true;

    /// <summary>Show names under app and group icons. Off: names appear on hover.</summary>
    public bool ShowNames { get; set; }

    /// <summary>Per-group tile look, keyed by group name.</summary>
    public Dictionary<string, GroupStyle> GroupStyles { get; set; } = new();

    public GroupStyle? GetGroupStyle(string group)
    {
        foreach (var kv in GroupStyles)
            if (string.Equals(kv.Key, group, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        return null;
    }

    public void SetGroupStyle(string group, GroupStyle? style)
    {
        foreach (var key in GroupStyles.Keys.Where(k => string.Equals(k, group, StringComparison.OrdinalIgnoreCase)).ToList())
            GroupStyles.Remove(key);
        if (style != null && (style.Glyph != null || style.Color != null || style.Preview || style.View != null))
            GroupStyles[group] = style;
    }

    /// <summary>
    /// Icons chosen for individual apps, keyed by shortcut file name (so a pinned copy and the
    /// original share it). Values are icon specs: "file" or "file,index".
    /// </summary>
    public Dictionary<string, string> AppIcons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folders of icons to match apps against and to pick from, in priority order.</summary>
    public List<string> IconPacks { get; set; } = new();

    /// <summary>Use an icon-pack icon named after an app automatically (a hand-picked icon still wins).</summary>
    public bool MatchIconPacks { get; set; } = true;

    public string? GetAppIcon(string shortcutFileName) =>
        AppIcons.TryGetValue(shortcutFileName, out var spec) && !string.IsNullOrWhiteSpace(spec) ? spec : null;

    public void SetAppIcon(string shortcutFileName, string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) AppIcons.Remove(shortcutFileName);
        else AppIcons[shortcutFileName] = spec;
    }

    /// <summary>Keeps an app's chosen icon when its shortcut is renamed.</summary>
    public void RenameAppIcon(string fromFileName, string toFileName)
    {
        if (GetAppIcon(fromFileName) is not { } spec) return;
        AppIcons.Remove(fromFileName);
        AppIcons[toFileName] = spec;
    }

    /// <summary>
    /// Show a Desktop group with what's on your desktop, including This PC and the other system
    /// icons turned on in Windows. It also holds any files placed directly in the library folder,
    /// which otherwise form "Unsorted".
    /// </summary>
    public bool ShowDesktopGroup { get; set; } = true;

    /// <summary>Folders to show as the desktop instead of the real ones (rendering and tests). Not saved.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? DesktopFoldersOverride { get; set; }

    /// <summary>System desktop icons to show instead of the ones turned on in Windows (rendering and tests). Not saved.</summary>
    [JsonIgnore]
    public IReadOnlyList<ShelfItem>? DesktopShellItemsOverride { get; set; }

    /// <summary>Show a "Recent" section with the most recently launched apps.</summary>
    public bool ShowRecent { get; set; } = true;

    public int RecentCount { get; set; } = 8;

    /// <summary>Custom app order per section (section name → shortcut file names). Unlisted apps follow alphabetically.</summary>
    public Dictionary<string, List<string>> ItemOrder { get; set; } = new();

    /// <summary>Icon size in a sub-folder's list (16 to 128 px).</summary>
    public double FolderIconSize { get; set; } = 16;

    /// <summary>Sort order per sub-folder, keyed by the folder's full path. Unlisted folders sort by name.</summary>
    public Dictionary<string, FolderSort> FolderSorts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public FolderSort GetFolderSort(string dir) =>
        FolderSorts.TryGetValue(dir.TrimEnd('\\'), out var s) ? s : FolderSort.Default;

    public void SetFolderSort(string dir, FolderSort sort)
    {
        dir = dir.TrimEnd('\\');
        if (sort == FolderSort.Default) FolderSorts.Remove(dir);
        else FolderSorts[dir] = sort;
    }

    /// <summary>Set once the first-run import has been offered.</summary>
    public bool FirstRunDone { get; set; }

    public List<string> GetItemOrder(string section)
    {
        foreach (var kv in ItemOrder)
            if (string.Equals(kv.Key, section, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        return new();
    }

    public void SetItemOrder(string section, List<string> fileNames)
    {
        foreach (var key in ItemOrder.Keys.Where(k => string.Equals(k, section, StringComparison.OrdinalIgnoreCase)).ToList())
            ItemOrder.Remove(key);
        if (fileNames.Count > 0) ItemOrder[section] = fileNames;
    }

    /// <summary>Carries per-section settings over when a section folder is renamed.</summary>
    public void RenameSection(string from, string to)
    {
        int i = SectionOrder.FindIndex(n => string.Equals(n, from, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) SectionOrder[i] = to;
        if (GetSectionIconSize(from) is double size) { SetSectionIconSize(from, null); SetSectionIconSize(to, size); }
        if (IsCollapsed(from)) { SetCollapsed(from, false); SetCollapsed(to, true); }
        var order = GetItemOrder(from);
        if (order.Count > 0) { SetItemOrder(from, new()); SetItemOrder(to, order); }
        if (GetGroupStyle(from) is { } style) { SetGroupStyle(from, null); SetGroupStyle(to, style); }
    }

    public void ForgetSection(string name)
    {
        SectionOrder.RemoveAll(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        SetSectionIconSize(name, null);
        SetCollapsed(name, false);
        SetItemOrder(name, new());
        SetGroupStyle(name, null);
    }

    [JsonIgnore]
    public static string DefaultLibraryPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LaunchToaster Library");

    [JsonIgnore]
    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaunchToaster");

    [JsonIgnore]
    public static string SettingsPath => Path.Combine(ConfigDir, "settings.json");

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public double? GetSectionIconSize(string section)
    {
        foreach (var kv in SectionIconSizes)
            if (string.Equals(kv.Key, section, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        return null;
    }

    public void SetSectionIconSize(string section, double? size)
    {
        foreach (var key in SectionIconSizes.Keys.Where(k => string.Equals(k, section, StringComparison.OrdinalIgnoreCase)).ToList())
            SectionIconSizes.Remove(key);
        if (size is double s)
            SectionIconSizes[section] = ClampIcon(s);
    }

    public bool IsCollapsed(string section) =>
        CollapsedSections.Any(s => string.Equals(s, section, StringComparison.OrdinalIgnoreCase));

    public void SetCollapsed(string section, bool collapsed)
    {
        CollapsedSections.RemoveAll(s => string.Equals(s, section, StringComparison.OrdinalIgnoreCase));
        if (collapsed) CollapsedSections.Add(section);
    }

    public static double ClampIcon(double size) => Math.Clamp(Math.Round(size), MinIconSize, MaxIconSize);

    public static ShelfSettings Load(string? path = null)
    {
        path ??= SettingsPath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<ShelfSettings>(File.ReadAllText(path), JsonOptions);
                if (s != null) return s.Normalize();
            }
        }
        catch (Exception)
        {
            // A broken settings file falls back to defaults; the bad file is kept for inspection.
            try { File.Copy(path, path + ".bad", overwrite: true); } catch { }
        }
        return new ShelfSettings();
    }

    public void Save(string? path = null)
    {
        path ??= SettingsPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    ShelfSettings Normalize()
    {
        if (string.IsNullOrWhiteSpace(LibraryPath)) LibraryPath = DefaultLibraryPath;
        LibraryPath = Environment.ExpandEnvironmentVariables(LibraryPath);
        IconSize = ClampIcon(IconSize);
        ShelfIconSize = ClampIcon(ShelfIconSize <= 0 ? IconSize : ShelfIconSize);
        Width = Math.Clamp(Width, MinWidth, MaxWidth);
        SectionIconSizes ??= new();
        SectionOrder ??= new();
        CollapsedSections ??= new();
        ItemOrder ??= new();
        GroupStyles ??= new();
        // Rebuilt so lookups ignore case whatever the JSON reader created.
        AppIcons = new Dictionary<string, string>(AppIcons ?? new(), StringComparer.OrdinalIgnoreCase);
        FolderSorts = new Dictionary<string, FolderSort>(FolderSorts ?? new(), StringComparer.OrdinalIgnoreCase);
        FolderIconSize = ClampIcon(FolderIconSize);
        IconPacks = (IconPacks ?? new()).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        HandleHoverMs = Math.Clamp(HandleHoverMs, 0, 3000);
        GroupHoverMs = Math.Clamp(GroupHoverMs, 100, 3000);
        HandleOffset = double.IsFinite(HandleOffset) ? Math.Clamp(HandleOffset, 0, 1) : 0.5;
        RecentCount = Math.Clamp(RecentCount, 1, 40);
        FlyoutColumns = Math.Clamp(FlyoutColumns, 1, 12);
        return this;
    }
}
