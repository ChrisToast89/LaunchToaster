using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using LaunchToaster.Core;

namespace LaunchToaster;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        Raise(name!);
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public enum InsertMarker { None, Before, After }

public sealed class InverseBoolToVisibility : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type t, object p, System.Globalization.CultureInfo c) =>
        value is true ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;

    public object ConvertBack(object value, Type t, object p, System.Globalization.CultureInfo c) =>
        value is System.Windows.Visibility.Collapsed;
}

public sealed class ItemVM : Observable
{
    public ItemVM(ShelfItem item, SectionVM section)
    {
        Name = item.Name;
        Path = item.Path;
        Section = section;
    }

    /// <summary>A file or folder listed inside an open sub-folder (not an app in the library).</summary>
    public ItemVM(FolderEntry entry, SectionVM section, string detail)
    {
        Name = entry.Name;
        Path = entry.Path;
        Section = section;
        Entry = entry;
        Detail = detail;
    }

    public string Name { get; }
    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>Set for files and folders inside a sub-folder.</summary>
    public FolderEntry? Entry { get; }
    public bool IsEntry => Entry != null;

    /// <summary>The sort column's value shown at the end of a list row (size, type or date); empty when sorted by name.</summary>
    public string Detail { get; } = "";

    /// <summary>The real section the shortcut lives in (also for copies shown under Recent).</summary>
    public SectionVM Section { get; }

    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";

    ImageSource? _icon;
    public ImageSource? Icon
    {
        get => _icon;
        set { if (Set(ref _icon, value)) Raise(nameof(ShowFallback)); }
    }

    public bool ShowFallback => _icon == null;

    bool _isVisible = true;
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    bool _isBroken;
    public bool IsBroken
    {
        get => _isBroken;
        set { if (Set(ref _isBroken, value)) Raise(nameof(ToolTipText)); }
    }

    public string ToolTipText =>
        _isBroken ? $"{Name}\nThe app this points to is missing (uninstalled or moved)."
        : Entry is { IsFolder: false } e ? $"{FileName}\n{FolderBrowser.FormatSize(e.Size)}, modified {e.Modified:g}"
        : Name;

    bool _isBestMatch;
    /// <summary>The app Enter will launch while searching.</summary>
    public bool IsBestMatch { get => _isBestMatch; set => Set(ref _isBestMatch, value); }

    InsertMarker _marker;
    public InsertMarker Marker { get => _marker; set => Set(ref _marker, value); }

    public int UsageCount { get; set; }

    /// <summary>Icon fetch has been queued (icons load lazily: big libraries only pay for what's on screen).</summary>
    public bool IconRequested { get; set; }

    /// <summary>Search score: 0 = no match, 4 = name starts with query, 3 = initials ("vs" → Visual Studio), 2 = a later word starts with it, 1 = contains.</summary>
    public int Match(string query)
    {
        if (query.Length == 0) return 1;
        if (Name.StartsWith(query, StringComparison.CurrentCultureIgnoreCase)) return 4;
        if (query.Length >= 2 && Initials.StartsWith(query, StringComparison.CurrentCultureIgnoreCase)) return 3;
        if (Words.Any(w => w.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))) return 2;
        return Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ? 1 : 0;
    }

    string[]? _words;
    string[] Words => _words ??= Name.Split(new[] { ' ', '-', '_', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);

    string? _initials;
    string Initials => _initials ??= new string(Words.Select(w => w[0]).ToArray());
}

public sealed class SectionVM : Observable
{
    public SectionVM(ShelfSection section, bool isVirtual = false)
    {
        Name = section.Name;
        Path = section.Path;
        IsRoot = section.IsRoot;
        IsDesktop = section.IsDesktop;
        Folders = new[] { section.Path }.Concat(section.ExtraFolders).Select(f => f.TrimEnd('\\')).ToArray();
        IsVirtual = isVirtual;
        foreach (var item in section.Items) Items.Add(new ItemVM(item, this));
        _visibleCount = Items.Count;
    }

    /// <summary>The Desktop group: your desktop's contents, live.</summary>
    public bool IsDesktop { get; }

    /// <summary>Every folder this section shows files from; the first is where new things go.</summary>
    public string[] Folders { get; } = Array.Empty<string>();

    /// <summary>True when a file in <paramref name="dir"/> belongs to this section.</summary>
    public bool Holds(string? dir) =>
        dir != null && Folders.Any(f => f.Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    /// <summary>A computed section (e.g. search results) over apps that belong to other sections.</summary>
    public SectionVM(string name, System.Collections.Generic.IEnumerable<ItemVM> items)
    {
        Name = name;
        Path = "";
        IsVirtual = true;
        foreach (var item in items) Items.Add(item);
        _visibleCount = Items.Count;
    }

    public string Name { get; }
    public string Path { get; }

    /// <summary>The "Unsorted" section showing files that sit directly in the library folder.</summary>
    public bool IsRoot { get; }

    /// <summary>A computed section (Recent) with no folder behind it.</summary>
    public bool IsVirtual { get; }

    public bool IsPinned => !IsVirtual && !IsRoot && !IsDesktop && string.Equals(Name, Library.PinnedName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Key used for this section's saved order, size and collapsed state.</summary>
    public string SettingsKey => IsRoot ? Library.UnsortedName : IsVirtual ? "::" + Name : Name;

    public ObservableCollection<ItemVM> Items { get; } = new();

    double _iconSize = 44;
    public double IconSize
    {
        get => _iconSize;
        set
        {
            if (!Set(ref _iconSize, value)) return;
            Raise(nameof(ShowLabels));
            Raise(nameof(MinCellWidth));
            Raise(nameof(InitialFontSize));
        }
    }

    public bool HasSizeOverride { get; set; }

    bool _namesEnabled;
    /// <summary>The "Show names under icons" setting.</summary>
    public bool NamesEnabled
    {
        get => _namesEnabled;
        set { if (Set(ref _namesEnabled, value)) { Raise(nameof(ShowLabels)); Raise(nameof(MinCellWidth)); } }
    }

    GroupView _view = GroupView.Icons;
    /// <summary>How this section's apps are laid out: icons, named icons, or a list.</summary>
    public GroupView View
    {
        get => _view;
        set
        {
            if (!Set(ref _view, value)) return;
            Raise(nameof(IsList));
            Raise(nameof(ShowLabels));
            Raise(nameof(MinCellWidth));
        }
    }

    public bool IsList => _view == GroupView.List;

    public bool ShowLabels => _view == GroupView.NamedIcons;

    // ----- folder-tile look -----

    string _glyph = GroupIcons.GlyphText(GroupIcons.FolderGlyph);
    public string Glyph { get => _glyph; set => Set(ref _glyph, value); }

    Brush _tileBrush = Brushes.SteelBlue;
    public Brush TileBrush { get => _tileBrush; set => Set(ref _tileBrush, value); }

    bool _usePreview;
    public bool UsePreview { get => _usePreview; set => Set(ref _usePreview, value); }
    /// <summary>A list is one app per row: a minimum cell wider than any shelf forces a single column.</summary>
    public double MinCellWidth => IsList ? 100_000 : GridMath.MinCellWidth(_iconSize, ShowLabels);
    public double InitialFontSize => Math.Max(10, Math.Round(_iconSize * 0.45));

    bool _isCollapsed;
    public bool IsCollapsed
    {
        get => _isCollapsed;
        set { if (Set(ref _isCollapsed, value)) RaiseExpanded(); }
    }

    bool _searching;
    public bool Searching
    {
        get => _searching;
        set { if (Set(ref _searching, value)) { RaiseExpanded(); Raise(nameof(IsVisible)); } }
    }

    void RaiseExpanded()
    {
        Raise(nameof(IsExpanded));
        Raise(nameof(ChevronGlyph));
        Raise(nameof(HeaderHelp));
        Raise(nameof(ShowDropHint));
    }

    /// <summary>Collapsed sections open up while a search is active so matches are visible.</summary>
    public bool IsExpanded => !_isCollapsed || _searching;

    public string ChevronGlyph => IsExpanded ? "" : "";

    public string HeaderHelp => $"{Name}, {Items.Count} apps, {(IsExpanded ? "expanded" : "collapsed")}";

    public bool ShowDropHint => Items.Count == 0 && IsExpanded && !IsVirtual;

    int _visibleCount;
    public int VisibleCount { get => _visibleCount; set { if (Set(ref _visibleCount, value)) Raise(nameof(IsVisible)); } }

    /// <summary>
    /// While searching, sections without matches (and the Recent copy, to avoid duplicates) hide.
    /// Empty sections otherwise stay visible so they can take drops.
    /// </summary>
    public bool IsVisible => !_searching ? !((IsVirtual || IsPinned) && Items.Count == 0) : !IsVirtual && _visibleCount > 0;

    bool _isDropTarget;
    public bool IsDropTarget { get => _isDropTarget; set => Set(ref _isDropTarget, value); }

    bool _showHeader = true;
    /// <summary>False when this section is the open folder (the back bar names it instead).</summary>
    public bool ShowHeader { get => _showHeader; set => Set(ref _showHeader, value); }

    /// <summary>The first apps, shown as a mini grid on the folder tile.</summary>
    public System.Collections.Generic.IEnumerable<ItemVM> Preview => Items.Take(9);

    double _folderSize = 44;
    public double FolderSize
    {
        get => _folderSize;
        set { if (Set(ref _folderSize, value)) { Raise(nameof(PreviewIconSize)); Raise(nameof(GlyphSize)); Raise(nameof(TileCorner)); } }
    }

    /// <summary>Rounded-square corners that stay in proportion from 16 to 128 px.</summary>
    public System.Windows.CornerRadius TileCorner => new(Math.Round(_folderSize * 0.22));

    public double PreviewIconSize => Math.Max(5, Math.Floor((_folderSize - 6) / 3) - 1);
    public double GlyphSize => Math.Round(_folderSize * 0.48);

    bool _sectionDropBefore;
    /// <summary>A dragged section header would land just above this one.</summary>
    public bool SectionDropBefore { get => _sectionDropBefore; set => Set(ref _sectionDropBefore, value); }
}
