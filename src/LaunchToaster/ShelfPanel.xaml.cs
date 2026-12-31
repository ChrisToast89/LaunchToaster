using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LaunchToaster.Core;
using GroupStyle = LaunchToaster.Core.GroupStyle;

namespace LaunchToaster;

public partial class ShelfPanel : UserControl
{
    const string ItemFormat = "LaunchToaster.Item";
    const string SectionFormat = "LaunchToaster.Section";
    const string RecentName = "Recent";

    readonly ShelfSettings _settings;
    readonly UsageStore _usage;
    readonly bool _offscreen;
    /// <summary>Every section (the model). What's on screen is <see cref="_inline"/> plus <see cref="_folders"/>.</summary>
    readonly ObservableCollection<SectionVM> _sections = new();
    /// <summary>Sections shown with their apps laid out: Pinned and Recent at home, the open folder, or search results.</summary>
    readonly ObservableCollection<SectionVM> _inline = new();
    /// <summary>Groups shown as folder tiles on the home view.</summary>
    readonly ObservableCollection<SectionVM> _folders = new();
    readonly DispatcherTimer _reloadTimer;
    readonly DispatcherTimer _saveTimer;
    readonly DispatcherTimer _backTimer;
    string? _openFolder;
    Dictionary<string, string> _autoColors = new();

    public static readonly DependencyProperty FolderMinCellProperty = DependencyProperty.Register(
        nameof(FolderMinCell), typeof(double), typeof(ShelfPanel), new PropertyMetadata(80.0));

    /// <summary>Narrowest a folder tile's cell may be (drives the folder grid's column count).</summary>
    public double FolderMinCell
    {
        get => (double)GetValue(FolderMinCellProperty);
        set => SetValue(FolderMinCellProperty, value);
    }
    FileSystemWatcher? _watcher;
    Point _dragStart;
    object? _pressed;
    bool _suppressClick;
    int _reloadGeneration;

    /// <summary>An app was launched.</summary>
    public event Action? Launched;

    /// <summary>The pin button was clicked.</summary>
    public event Action? ToggleModeRequested;

    /// <summary>The ⋯ button was clicked; the host fills the menu.</summary>
    public event Action<ContextMenu>? MenuRequested;

    /// <summary>The empty-library "Import apps…" button was clicked.</summary>
    public event Action? ImportRequested;

    /// <summary>A modal dialog is opening or closing (the summoned window shouldn't auto-hide meanwhile).</summary>
    public event Action<bool>? DialogOpen;

    /// <param name="offscreen">Rendering to an image: load icons synchronously, don't watch or touch usage.</param>
    public ShelfPanel(ShelfSettings settings, UsageStore usage, bool offscreen = false)
    {
        _settings = settings;
        _usage = usage;
        _offscreen = offscreen;
        InitializeComponent();
        SectionsList.ItemsSource = _inline;
        FolderList.ItemsSource = _folders;

        _backTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _backTimer.Tick += (_, _) => { _backTimer.Stop(); GoHome(); };
        _reloadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _reloadTimer.Tick += (_, _) => { _reloadTimer.Stop(); Reload(); };
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSettings(); };

        // Auto-scroll must see drags even when a group handles them.
        Scroller.AddHandler(DragDrop.DragOverEvent, new DragEventHandler(Scroller_DragOver), handledEventsToo: true);
        // Using a hover-opened group (a click, a drag, a right-click) keeps it open.
        FlyoutBox.AddHandler(PreviewMouseDownEvent, new RoutedEventHandler(FlyoutBox_Engaged), handledEventsToo: true);
        FlyoutBox.AddHandler(ContextMenuOpeningEvent, new RoutedEventHandler(FlyoutBox_Engaged), handledEventsToo: true);
        FlyoutBox.MouseEnter += FlyoutBox_MouseEnter;
        FlyoutBox.MouseLeave += FlyoutBox_MouseLeave;
        FlyoutBox.ContextMenuOpening += FlyoutBox_ContextMenuOpening;
        // The column's buttons appear when the cursor rests on the shelf (or its flyout), and when tabbed to.
        MouseEnter += Chrome_MouseEnter;
        MouseLeave += Chrome_MouseLeave;
        FlyoutBox.MouseEnter += Chrome_MouseEnter;
        FlyoutBox.MouseLeave += Chrome_MouseLeave;
        ColumnSearchButton.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is true && ChromeOnHover) SetChromeShown(true); };
        ColumnBottom.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is true && ChromeOnHover) SetChromeShown(true); };

        IconSources.Configure(settings);
        UpdateIconResolution(reload: false);
        Reload();
        ApplyLayout();
        Theme.Changed += RestyleGroups;
        if (!offscreen) StartWatching();
        PreviewTextInput += Panel_PreviewTextInput;
        PreviewKeyDown += Panel_PreviewKeyDown;
    }

    public ShelfSettings Settings => _settings;

    public int MissingCount => _sections.Where(s => !s.IsVirtual).SelectMany(s => s.Items).Count(i => i.IsBroken);

    public bool IsLibraryEmpty => !_sections.Any(s => !s.IsVirtual && s.Items.Count > 0);

    // ---------- loading ----------

    public void Reload()
    {
        var scroll = Scroller.VerticalOffset;
        var focusedPath = (Keyboard.FocusedElement as FrameworkElement)?.DataContext is ItemVM fi ? fi.Path : null;
        _sections.Clear();
        int generation = ++_reloadGeneration;
        try
        {
            foreach (var s in Library.Load(_settings))
                _sections.Add(Configure(new SectionVM(s)));

            if (_settings.ShowRecent && !_offscreen)
            {
                var all = _sections.SelectMany(s => s.Items).ToList();
                var recentPaths = _usage.Recent(all.Select(i => i.Path), _settings.RecentCount);
                if (recentPaths.Count > 0)
                {
                    var recent = Configure(new SectionVM(new ShelfSection { Name = RecentName, Path = "" }, isVirtual: true));
                    foreach (var p in recentPaths)
                    {
                        var original = all.First(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase));
                        recent.Items.Add(new ItemVM(new ShelfItem(original.Name, original.Path), original.Section));
                    }
                    recent.VisibleCount = recent.Items.Count;
                    int at = _sections.Count > 0 && _sections[0].IsPinned ? 1 : 0;
                    _sections.Insert(at, recent);
                }
            }

            foreach (var item in _sections.SelectMany(s => s.Items))
                item.UsageCount = _usage.CountFor(item.Path);
            ComputeAutoColors();
            // Only what the home view shows; a folder's icons load when it's opened.
            foreach (var s in _sections)
            {
                StyleGroup(s);
                if (s.IsPinned) EnsureIcons(s.Items);
                else if (s.UsePreview) EnsureIcons(s.Preview);
            }

            if (!_offscreen) CheckBrokenAsync(generation);

            bool empty = IsLibraryEmpty;
            EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = $"Your shelf is empty. Import apps from your desktop and Start menu, or drag apps onto a section.\n\nLibrary: {_settings.LibraryPath}";
            ImportButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            EmptyState.Visibility = Visibility.Visible;
            EmptyText.Text = $"Couldn't read the library at {_settings.LibraryPath}.\n\n{ex.Message}\n\nChoose another folder in Settings.";
            ImportButton.Visibility = Visibility.Collapsed;
        }

        RefreshView();
        UpdateModeButton();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Scroller.ScrollToVerticalOffset(scroll);
            if (focusedPath != null) FocusTile(i => string.Equals(i.Path, focusedPath, StringComparison.OrdinalIgnoreCase));
        });
    }

    void EnsureIcons(IEnumerable<ItemVM> items)
    {
        foreach (var item in items)
        {
            if (item.IconRequested) continue;
            item.IconRequested = true;
            if (item.Entry is { } entry)
            {
                if (_offscreen) item.Icon = IconLoader.LoadEntryNow(entry.Path, entry.IsFolder);
                else { var e = item; IconLoader.RequestEntry(entry.Path, entry.IsFolder, img => e.Icon = img); }
            }
            else if (_offscreen) item.Icon = IconLoader.LoadNow(item.Path);
            else { var vm = item; IconLoader.Request(item.Path, img => vm.Icon = img); }
        }
    }

    /// <summary>Group tiles are the same size as app icons.</summary>
    double FolderSize => _settings.ShelfIconSize;

    /// <summary>
    /// Colors for groups without one of their own: shades of the Windows accent (top to bottom of
    /// the shelf) under the Windows theme, otherwise the fixed palette with no two groups alike.
    /// </summary>
    void ComputeAutoColors()
    {
        var groups = _sections.Where(s => !s.IsVirtual && !s.IsPinned).Select(s => s.SettingsKey).ToList();
        if (Theme.Shades != null)
        {
            _autoColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < groups.Count; i++)
                if (Theme.GroupShade(i, groups.Count) is { } c) _autoColors[groups[i]] = Hex(c);
        }
        else _autoColors = GroupIcons.AssignColors(groups, key => _settings.GetGroupStyle(key)?.Color);
    }

    static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Recolors the group tiles (after a theme or accent change).</summary>
    public void RestyleGroups()
    {
        ComputeAutoColors();
        foreach (var s in _sections) StyleGroup(s);
    }
    /// <summary>Applies the group's glyph, color and preview choice to its folder tile.</summary>
    void StyleGroup(SectionVM s)
    {
        var style = s.IsVirtual ? null : _settings.GetGroupStyle(s.SettingsKey);
        var glyph = s.IsVirtual ? GroupIcons.RecentGlyph : style?.Glyph ?? GroupIcons.GlyphFor(s.Name);
        s.Glyph = GroupIcons.GlyphText(glyph);
        s.TileBrush = BrushFrom(style?.Color ?? (s.IsVirtual ? (Theme.NeutralShade is { } n ? Hex(n) : "#5B6B7F")
            : _autoColors.TryGetValue(s.SettingsKey, out var auto) ? auto : GroupIcons.ColorFor(s.Name)));
        s.UsePreview = style?.Preview == true;
    }

    static Brush BrushFrom(string hex)
    {
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        catch { return Brushes.SteelBlue; }
    }

    // ---------- views: home (Pinned, Recent, folder tiles) / open folder / search results ----------

    public bool InFolder => _openFolder != null && SearchBox.Text.Trim().Length == 0;

    /// <summary>Column layout: a narrow stack whose groups and search open in a flyout beside it.</summary>
    public bool ColumnLayout => _settings.Layout == ShelfLayout.Column;

    /// <summary>Raised when the shelf's natural width changes (Column layout follows the icon size).</summary>
    public event Action? WidthChanged;

    /// <summary>Tallest the flyout may grow (device-independent pixels); the host sets it from the monitor.</summary>
    public double FlyoutMaxHeight { get; set; } = 700;

    readonly ObservableCollection<SectionVM> _flyout = new();
    bool _searchMode;
    FrameworkElement? _flyoutAnchor;
    /// <summary>The group whose tile opened the flyout (null for search).</summary>
    string? _anchorKey;
    /// <summary>
    /// Where that tile's top was when it was clicked. Opening a group rebuilds the tiles, so the
    /// clicked button may be gone by the time the popup is placed; this remembers its position.
    /// </summary>
    double? _anchorY;
    /// <summary>That tile's height.</summary>
    double _anchorHeight;

    double? TopOf(FrameworkElement? el) =>
        el != null && Shown(el) && IsAncestorOf(el) ? el.TranslatePoint(new Point(0, 0), this).Y : null;

    /// <summary>Remembers where <paramref name="el"/> is, for placing the flyout after the tiles are rebuilt.</summary>
    void RememberAnchor(FrameworkElement? el)
    {
        if (TopOf(el) is not double top) return;
        _anchorY = top;
        _anchorHeight = el!.ActualHeight;
    }

    /// <summary>Top and bottom of the icon that opened the flyout, relative to the shelf's top.</summary>
    (double Top, double Bottom) AnchorSpan()
    {
        var live = _anchorKey != null ? FindFolderButton(_anchorKey) : _flyoutAnchor;
        if (TopOf(live) is double top) return (top, top + live!.ActualHeight);
        double y = _anchorY ?? 0;
        return (y, y + _anchorHeight);
    }

    /// <summary>
    /// Where the flyout's top goes, relative to the shelf's top. Opened from the upper half of the
    /// screen, its top lines up with the icon's top and it hangs down; from the lower half, its bottom
    /// lines up with the icon's bottom and it grows up. Either way it's kept inside
    /// <paramref name="areaTop"/>..<paramref name="areaBottom"/> (the screen's work area, same units).
    /// </summary>
    public double FlyoutTop(double flyoutHeight, double areaTop, double areaBottom)
    {
        var (top, bottom) = AnchorSpan();
        bool upperHalf = (top + bottom) / 2 < (areaTop + areaBottom) / 2;
        double y = upperHalf ? top : bottom - flyoutHeight;
        return Math.Max(areaTop, Math.Min(y, areaBottom - flyoutHeight));
    }

    /// <summary>Shows the controls for the current layout and moves the search box to where it lives.</summary>
    public void ApplyLayout()
    {
        bool column = ColumnLayout;
        TopBar.Visibility = column ? Visibility.Collapsed : Visibility.Visible;
        ColumnSearchButton.Visibility = column ? Visibility.Visible : Visibility.Collapsed;
        ColumnBottom.Visibility = column ? Visibility.Visible : Visibility.Collapsed;
        Scroller.VerticalScrollBarVisibility = column ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;

        var target = column ? (Panel)FlyoutSearchHost : TopBarGrid;
        if (SearchArea.Parent != target)
        {
            ((Panel)SearchArea.Parent).Children.Remove(SearchArea);
            target.Children.Add(SearchArea);
        }
        if (column) ShowSearchBox(false); else SearchButton.Visibility = SearchArea.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (!column) CloseFlyout();
        SizeColumnButtons();
        UpdateModeButton();
        UpdateChrome();
        RefreshView();
    }

    /// <summary>The column's search, mode and menu buttons follow the shelf icon size so they never overhang it.</summary>
    void SizeColumnButtons()
    {
        double size = Math.Clamp(_settings.ShelfIconSize + 4, 22, 32);
        foreach (var b in new[] { ColumnSearchButton, ColumnModeButton, ColumnMenuButton })
        {
            b.Width = size;
            b.Height = size;
            b.FontSize = Math.Round(size * 0.42);
        }
    }

    void RefreshView()
    {
        var q = SearchBox.Text.Trim();
        _inline.Clear();
        _folders.Clear();
        _flyout.Clear();
        double folderSize = FolderSize;
        FolderMinCell = GridMath.MinCellWidth(folderSize, labels: _settings.ShowNames);
        foreach (var s in _sections)
        {
            s.ShowHeader = true;
            s.NamesEnabled = _settings.ShowNames;
            s.View = ViewFor(s);
            s.FolderSize = folderSize;
            s.VisibleCount = s.Items.Count;
            foreach (var i in s.Items) { i.IsVisible = true; i.IsBestMatch = false; }
        }

        var open = _openFolder == null ? null : _sections.FirstOrDefault(s => s.SettingsKey == _openFolder);
        if (open == null) _openFolder = null;
        NoResults.Visibility = Visibility.Collapsed;

        if (ColumnLayout)
        {
            RefreshColumn(q, open);
            return;
        }

        if (q.Length > 0)
        {
            var results = SearchResults(q);
            if (results.Count > 0)
            {
                _inline.Add(ResultsSection(results));
            }
            else
            {
                NoResultsText.Text = $"No apps match “{q}”.";
                NoResults.Visibility = Visibility.Visible;
            }
            BackBar.Visibility = Visibility.Collapsed;
            GroupsLabel.Visibility = Visibility.Collapsed;
        }
        else if (open != null)
        {
            open.ShowHeader = false;
            open.IsCollapsed = false;
            EnsureIcons(open.Items);
            _inline.Add(open);
            BackBar.Visibility = Visibility.Visible;
            FolderTitle.Text = open.Name;
            FolderCount.Text = open.Items.Count.ToString();
            GroupsLabel.Visibility = Visibility.Collapsed;
        }
        else
        {
            // Pinned apps sit at the top with no heading; every group (Recent included) is a folder tile.
            foreach (var s in _sections)
            {
                if (s.IsPinned) { s.ShowHeader = false; s.IsCollapsed = false; _inline.Add(s); }
                else _folders.Add(s);
            }
            BackBar.Visibility = Visibility.Collapsed;
            bool pinnedShown = _inline.Any(s => s.Items.Count > 0);
            GroupsLabel.Visibility = pinnedShown && _folders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    List<ItemVM> SearchResults(string q) =>
        _sections.Where(s => !s.IsVirtual).SelectMany(s => s.Items)
            .Select(i => (Item: i, Score: i.Match(q)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Item.UsageCount)
            .ThenBy(x => x.Item.IsBroken)
            .ThenBy(x => x.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Item)
            .ToList();

    SectionVM ResultsSection(List<ItemVM> results)
    {
        var section = Configure(new SectionVM("Results", results));
        section.ShowHeader = false;
        section.IsCollapsed = false;
        EnsureIcons(results);
        results[0].IsBestMatch = true;
        return section;
    }

    /// <summary>Column layout: the stack always shows pinned apps and group icons; a group or search goes in the flyout.</summary>
    void RefreshColumn(string q, SectionVM? open)
    {
        BackBar.Visibility = Visibility.Collapsed;
        foreach (var s in _sections)
        {
            if (s.IsPinned) { s.ShowHeader = false; s.IsCollapsed = false; _inline.Add(s); }
            else _folders.Add(s);
        }
        bool pinnedShown = _inline.Any(s => s.Items.Count > 0);
        GroupsLabel.Visibility = pinnedShown && _folders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        FlyoutEmpty.Visibility = Visibility.Collapsed;
        FlyoutBack.Visibility = Visibility.Collapsed;
        SortBar.Visibility = Visibility.Collapsed;
        if (_searchMode || q.Length > 0 || open == null) ClearSubFolder();
        if (_searchMode || q.Length > 0)
        {
            _transient = false;   // search replaces a hover-opened group and stays
            FlyoutTitle.Visibility = Visibility.Collapsed;
            ShowSearchBox(true);
            var results = q.Length > 0 ? SearchResults(q) : new List<ItemVM>();
            if (results.Count > 0) _flyout.Add(ResultsSection(results));
            FlyoutEmpty.Text = q.Length == 0 ? "Type to search all your apps." : $"No apps match “{q}”.";
            FlyoutEmpty.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FlyoutCount.Text = results.Count > 0 ? results.Count.ToString() : "";
            _anchorKey = null;
            RememberAnchor(ColumnSearchButton);
            ShowFlyout(ColumnSearchButton, _flyout.FirstOrDefault(), results.Count);
        }
        else if (open != null)
        {
            if (_subPath.Count > 0) ShowSubFolder(open);
            else ShowGroup(open);
        }
        else
        {
            _transient = false;
            Flyout.IsOpen = false;
        }
    }

    /// <summary>The flyout shows a group's own apps (and sub-folders).</summary>
    void ShowGroup(SectionVM open)
    {
        StopSubWatching();
        FlyoutTitle.ToolTip = null;
        ShowSearchBox(false);
        FlyoutTitle.Visibility = Visibility.Visible;
        FlyoutTitle.Text = open.Name;
        FlyoutCount.Text = open.Items.Count.ToString();
        open.ShowHeader = false;
        open.IsCollapsed = false;
        EnsureIcons(open.Items);
        _flyout.Add(open);
        if (open.Items.Count == 0) { FlyoutEmpty.Text = "Empty. Drag apps here."; FlyoutEmpty.Visibility = Visibility.Visible; }
        if (_anchorKey != open.SettingsKey) { _anchorKey = open.SettingsKey; RememberAnchor(FindFolderButton(open.SettingsKey)); }
        ShowFlyout(FindFolderButton(open.SettingsKey), open, open.Items.Count);
    }

    Button? FindFolderButton(string key) =>
        Buttons(FolderList).FirstOrDefault(b => b.DataContext is SectionVM s && s.SettingsKey == key);

    /// <summary>Sizes the flyout for <paramref name="section"/>'s apps (its icon size and view) and opens it beside <paramref name="anchor"/>.</summary>
    void ShowFlyout(FrameworkElement? anchor, SectionVM? section, int count)
    {
        double icon = section?.IconSize ?? _settings.IconSize;
        var view = section?.View ?? GroupView.Icons;
        double width;
        double rowHeight;
        int rows;
        if (view == GroupView.List)
        {
            // One app per row: room for the icon and a readable name (and, in a sub-folder, file names and the sort column).
            width = Math.Max(SubFolder != null ? 300 : 200, icon + 190);
            rowHeight = icon + 8;
            rows = Math.Max(1, count);
        }
        else
        {
            bool names = view == GroupView.NamedIcons;
            double cell = GridMath.MinCellWidth(icon, names);
            int cols = Math.Clamp(count, 3, _settings.FlyoutColumns + (icon <= 24 ? 3 : 0));
            width = cols * cell;
            rowHeight = icon + 6 + (names ? 18 : 0);
            rows = (int)Math.Ceiling(Math.Max(1, count) / (double)cols);
        }
        bool scrolls = rows * rowHeight + 60 > FlyoutMaxHeight;
        // 14 = flyout padding and border, 4 = the group box's own border, plus room for a scrollbar.
        FlyoutBox.Width = width + 18 + (scrolls ? 14 : 0);
        FlyoutBox.MaxHeight = FlyoutMaxHeight;
        FlyoutList.ItemsSource = _flyout;
        _flyoutAnchor = anchor;
        Flyout.PlacementTarget = this;
        Flyout.CustomPopupPlacementCallback = PlaceFlyout;
        if (Flyout.IsOpen) Flyout.IsOpen = false;   // reopen so placement is recalculated for the new anchor/size
        Flyout.IsOpen = true;
        FlyoutScroller.ScrollToTop();
    }

    /// <summary>Beside the column on its inner side, level with the icon that opened it (see <see cref="FlyoutTop"/>).</summary>
    CustomPopupPlacement[] PlaceFlyout(Size popup, Size target, Point offset)
    {
        // The callback's sizes can be in device pixels; scale our own measurements to match.
        double scale = ActualWidth > 0 ? target.Width / ActualWidth : 1;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        // The work area of this screen, in DIPs relative to the shelf's top. WPF's own on-screen nudge
        // ignores the taskbar, so the flyout is kept clear of it here.
        double areaTop = -1e6, areaBottom = 1e6;
        try
        {
            var origin = PointToScreen(new Point(0, 0));
            var mid = PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2));
            if (Native.WorkAreaAt((int)mid.X, (int)mid.Y) is { } work)
            {
                areaTop = (work.Top - origin.Y) / dpi;
                areaBottom = (work.Bottom - origin.Y) / dpi;
            }
        }
        catch (InvalidOperationException) { /* not on screen */ }
        double y = FlyoutTop(popup.Height / scale, areaTop, areaBottom) * scale;
        double gap = 4 * scale;
        double x = _settings.Edge == DockEdge.Left ? target.Width + gap : -popup.Width - gap;
        return new[] { new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Vertical) };
    }

    public bool FlyoutOpen => Flyout.IsOpen;


    /// <summary>All sections in display order (for the tray menu).</summary>
    public IReadOnlyList<SectionVM> AllSections => _sections;

    /// <summary>Launches an app by its shortcut path (from the tray menu), recording it like a shelf launch.</summary>
    public void LaunchPath(string path)
    {
        var item = _sections.SelectMany(s => s.Items).FirstOrDefault(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));
        if (item != null) Launch(item);
    }

    /// <summary>For off-screen rendering: takes the flyout's content out of its popup so it can be drawn beside the column.</summary>
    public UIElement? DetachFlyoutForRender()
    {
        // Off screen a popup never actually opens, so go by whether there's flyout content.
        if (_flyout.Count == 0 && !_searchMode && _openFolder == null) return null;
        Flyout.IsOpen = false;
        var child = Flyout.Child;
        Flyout.Child = null;
        return child;
    }

    /// <summary>Closes the flyout and forgets the open group and any search.</summary>
    public void CloseFlyout()
    {
        bool had = Flyout.IsOpen || _searchMode || _openFolder != null || SearchBox.Text.Length > 0;
        StopHover();
        ClearSubFolder();
        _transient = false;
        _searchMode = false;
        _openFolder = null;
        Flyout.IsOpen = false;
        if (!had) return;
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";   // triggers RefreshView
        else RefreshView();
    }

    /// <summary>True when a screen point (physical pixels) is over the shelf's visible parts or its flyout.</summary>
    public bool ContainsScreenPoint(int x, int y)
    {
        bool Over(FrameworkElement el)
        {
            if (!el.IsVisible || el.ActualWidth <= 0) return false;
            var tl = el.PointToScreen(new Point(0, 0));
            var br = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
            return x >= tl.X && x < br.X && y >= tl.Y && y < br.Y;
        }
        return Over(this) || (Flyout.IsOpen && Over(FlyoutBox));
    }

    public void OpenFolder(SectionVM section) => OpenFolder(section, hovered: false);

    /// <param name="hovered">Opened by resting the cursor on the group: it closes when the cursor moves away, and keyboard focus stays put.</param>
    void OpenFolder(SectionVM section, bool hovered)
    {
        StopHover();
        if (ColumnLayout && _openFolder == section.SettingsKey && Flyout.IsOpen && !_searchMode)
        {
            if (hovered) return;
            if (_transient) { _transient = false; return; }   // a click keeps a hover-opened group open
            CloseFlyout();   // clicking the open group again closes it
            return;
        }
        _transient = hovered;
        ClearSubFolder();
        _openFolder = section.SettingsKey;
        _searchMode = false;
        _flyoutAnchor = FindFolderButton(section.SettingsKey);
        _anchorKey = section.SettingsKey;
        RememberAnchor(_flyoutAnchor);
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";   // triggers RefreshView
        else RefreshView();
        if (!ColumnLayout) Scroller.ScrollToTop();
        if (!hovered) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusTile(_ => true));
    }

    // ---------- opening a group by resting the cursor on it ----------

    /// <summary>The open group was opened by hovering, so it closes once the cursor has been away from it for a moment.</summary>
    bool _transient;
    DispatcherTimer? _hoverTimer;
    DispatcherTimer? _lingerTimer;
    string? _hoverKey;
    /// <summary>How long a hover-opened group stays open after the cursor leaves it and its icon.</summary>
    const int LingerMs = 500;

    void StopHover()
    {
        _hoverTimer?.Stop();
        _lingerTimer?.Stop();
        _hoverKey = null;
    }

    void Folder_MouseEnter(object sender, MouseEventArgs e)
    {
        if (!ColumnLayout || (sender as FrameworkElement)?.DataContext is not SectionVM s) return;
        _lingerTimer?.Stop();
        if (!_settings.HoverOpenGroups || e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed) return;
        if (Flyout.IsOpen && (!_transient || _openFolder == s.SettingsKey)) return;   // a clicked group or search stays put
        _hoverKey = s.SettingsKey;
        _hoverTimer ??= NewTimer(HoverTick);
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(_settings.GroupHoverMs);
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    void Folder_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverTimer?.Stop();
        _hoverKey = null;
        if (_transient) StartLinger();
    }

    void FlyoutBox_MouseEnter(object sender, MouseEventArgs e) => _lingerTimer?.Stop();

    void FlyoutBox_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_transient) StartLinger();
    }

    /// <summary>Clicking, dragging or right-clicking inside a hover-opened group keeps it open.</summary>
    void FlyoutBox_Engaged(object sender, RoutedEventArgs e)
    {
        if (!_transient) return;
        _transient = false;
        _lingerTimer?.Stop();
    }

    void HoverTick()
    {
        _hoverTimer!.Stop();
        var key = _hoverKey;
        _hoverKey = null;
        if (key == null || !ColumnLayout || Mouse.LeftButton == MouseButtonState.Pressed || Mouse.Captured != null) return;
        if (Flyout.IsOpen && !_transient) return;
        if (FindFolderButton(key) is not { IsMouseOver: true }) return;   // the cursor has moved on
        // The library may have reloaded since the cursor arrived; open the current copy of the group.
        if (_sections.FirstOrDefault(x => x.SettingsKey == key) is SectionVM s) OpenFolder(s, hovered: true);
    }

    void StartLinger()
    {
        _lingerTimer ??= NewTimer(LingerTick);
        _lingerTimer.Interval = TimeSpan.FromMilliseconds(LingerMs);
        _lingerTimer.Stop();
        _lingerTimer.Start();
    }

    void LingerTick()
    {
        _lingerTimer!.Stop();
        if (!_transient || !Flyout.IsOpen) return;
        bool held = FlyoutBox.IsMouseOver || Mouse.Captured != null
                    || (_openFolder != null && FindFolderButton(_openFolder) is { IsMouseOver: true })
                    || MenusOpen();
        if (held) { StartLinger(); return; }
        CloseFlyout();
    }

    /// <summary>A menu or tooltip is open besides the flyout itself.</summary>
    bool MenusOpen() =>
        PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Count(s => s.RootVisual?.GetType().Name == "PopupRoot")
        > (Flyout.IsOpen ? 1 : 0);

    // ---------- sub-folders: drilling into a folder inside a group ----------

    /// <summary>The folders opened inside the open group, outermost first (with the names they were opened by). Empty at the group itself.</summary>
    readonly List<(string Dir, string Name)> _subPath = new();
    FileSystemWatcher? _subWatcher;
    string? _subWatched;
    DispatcherTimer? _subRefreshTimer;

    string? SubFolder => _subPath.Count > 0 ? _subPath[^1].Dir : null;

    /// <summary>Opens a folder in the flyout: from a group's apps, Pinned, search results, or a folder already open.</summary>
    void OpenSubFolder(ItemVM from, string dir, FrameworkElement? source)
    {
        StopHover();
        _transient = false;
        if (!from.IsEntry)
        {
            // Entering from the group level: the flyout belongs to the item's group.
            var group = from.Section;
            _openFolder = group.SettingsKey;
            _searchMode = false;
            var button = FindFolderButton(group.SettingsKey);
            // A group's icon is found again live when placing; a pinned folder anchors on its own tile.
            _anchorKey = group.IsPinned ? null : group.SettingsKey;
            var anchor = button ?? (source != null && FlyoutBox.IsAncestorOf(source) ? _flyoutAnchor : source);
            _flyoutAnchor = anchor;
            RememberAnchor(anchor);
            _subPath.Clear();
        }
        _subPath.Add((dir, from.Name));
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";   // triggers RefreshView
        else RefreshView();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusTile(_ => true));
    }

    /// <summary>Opens a sub-folder of the open group (or of the open sub-folder) by its name (for rendering).</summary>
    public void OpenSubFolderByName(string name)
    {
        var item = _flyout.SelectMany(s => s.Items).FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
        if (item != null && FolderBrowser.FolderOf(item.Path) is string dir) OpenSubFolder(item, dir, null);
    }

    /// <summary>Sorts the open sub-folder (for rendering; nothing is saved off-screen).</summary>
    public void SortSubFolder(FolderSort sort)
    {
        if (SubFolder is string dir) SetSubSort(dir, sort);
    }

    /// <summary>Back up one folder. False when not inside a sub-folder.</summary>
    bool SubFolderUp()
    {
        if (_subPath.Count == 0) return false;
        var open = _openFolder == null ? null : _sections.FirstOrDefault(s => s.SettingsKey == _openFolder);
        _subPath.RemoveAt(_subPath.Count - 1);
        // A folder pinned to the shelf has no group to go back to.
        if (_subPath.Count == 0 && (open == null || open.IsPinned)) { CloseFlyout(); return true; }
        RefreshView();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusTile(_ => true));
        return true;
    }

    void FlyoutBack_Click(object sender, RoutedEventArgs e) => SubFolderUp();

    /// <summary>Fills the flyout with the current sub-folder of <paramref name="open"/>.</summary>
    void ShowSubFolder(SectionVM open)
    {
        // A folder that went away (deleted, drive unplugged): fall back to the nearest one still there.
        while (SubFolder is string gone && !Directory.Exists(gone)) _subPath.RemoveAt(_subPath.Count - 1);
        if (SubFolder is not string dir)
        {
            if (open.IsPinned) { _openFolder = null; Flyout.IsOpen = false; return; }
            ShowGroup(open);
            return;
        }
        ShowSearchBox(false);
        FlyoutTitle.Visibility = Visibility.Visible;
        FlyoutTitle.Text = (open.IsPinned ? "" : open.Name + "  ›  ") + string.Join("  ›  ", _subPath.Select(p => p.Name));
        FlyoutTitle.ToolTip = dir;
        var section = FillSubFolder(dir);
        ShowFlyout(FindFolderButton(open.SettingsKey) ?? _flyoutAnchor, section, section.Items.Count);
        WatchSubFolder(dir);
    }

    /// <summary>Reads the folder into the flyout (list, count, sort bar, notes). Returns the section shown.</summary>
    SectionVM FillSubFolder(string dir)
    {
        var sort = _settings.GetFolderSort(dir);
        List<FolderEntry> entries;
        int total;
        string? problem = null;
        try { (entries, total) = FolderBrowser.Read(dir, sort); }
        catch (Exception ex) { entries = new(); total = 0; problem = ex.Message; }

        var section = new SectionVM(Path.GetFileName(dir.TrimEnd('\\')) is { Length: > 0 } n ? n : dir, Array.Empty<ItemVM>())
        {
            ShowHeader = false,
            IsCollapsed = false,
            View = GroupView.List,
            IconSize = _settings.FolderIconSize,
        };
        var now = DateTime.Now;
        foreach (var e in entries)
        {
            var detail = sort.Key switch
            {
                FolderSortKey.Size => e.IsFolder ? "" : FolderBrowser.FormatSize(e.Size),
                FolderSortKey.Type => e.Type,
                FolderSortKey.Date => FolderBrowser.FormatDate(e.Modified, now),
                _ => "",
            };
            section.Items.Add(new ItemVM(e, section, detail));
        }
        section.VisibleCount = section.Items.Count;
        EnsureIcons(section.Items);

        _flyout.Clear();
        _flyout.Add(section);
        FlyoutCount.Text = total.ToString();
        FlyoutEmpty.Text = problem != null ? $"Couldn't open this folder.\n{problem}"
            : total == 0 ? "This folder is empty."
            : $"Showing {entries.Count} of {total}. Open the folder in Explorer to see the rest.";
        FlyoutEmpty.Visibility = problem != null || total == 0 || total > entries.Count ? Visibility.Visible : Visibility.Collapsed;
        FlyoutBack.Visibility = Visibility.Visible;
        BuildSortBar(dir, sort);
        return section;
    }

    void BuildSortBar(string dir, FolderSort sort)
    {
        SortBar.Children.Clear();
        foreach (var key in Enum.GetValues<FolderSortKey>())
        {
            bool on = key == sort.Key;
            var b = new Button
            {
                Style = (Style)FindResource("SortButton"),
                Content = key + (on ? (sort.Descending ? " ↓" : " ↑") : ""),
                FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                ToolTip = on ? "Click to reverse" : $"Sort by {key.ToString().ToLowerInvariant()}",
            };
            if (on) b.SetResourceReference(ForegroundProperty, "TextPrimary");
            System.Windows.Automation.AutomationProperties.SetName(b,
                $"Sort by {key}" + (on ? (sort.Descending ? ", descending" : ", ascending") : ""));
            var k = key;
            b.Click += (_, _) => SetSubSort(dir, _settings.GetFolderSort(dir).Toggle(k));
            SortBar.Children.Add(b);
        }
        SortBar.Visibility = Visibility.Visible;
    }

    void SetSubSort(string dir, FolderSort sort)
    {
        _settings.SetFolderSort(dir, sort);
        QueueSave();
        RefreshSubInPlace(keepScroll: false);
    }

    /// <summary>Re-reads the open sub-folder without reopening the flyout (after a sort change or a change on disk).</summary>
    void RefreshSubInPlace(bool keepScroll)
    {
        // Every way of closing the flyout leaves the sub-folder, so one being set means it's showing.
        if (SubFolder is not string dir) return;
        if (!Directory.Exists(dir)) { RefreshView(); return; }
        double offset = FlyoutScroller.VerticalOffset;
        FillSubFolder(dir);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FlyoutScroller.ScrollToVerticalOffset(keepScroll ? offset : 0));
    }

    /// <summary>Watches the open sub-folder so new screenshots and saved documents show up while it's open.</summary>
    void WatchSubFolder(string dir)
    {
        if (_offscreen || string.Equals(_subWatched, dir, StringComparison.OrdinalIgnoreCase)) return;
        StopSubWatching();
        try
        {
            var w = new FileSystemWatcher(dir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            void Changed() => Dispatcher.BeginInvoke(() =>
            {
                _subRefreshTimer ??= NewTimer(() => { _subRefreshTimer!.Stop(); RefreshSubInPlace(keepScroll: true); });
                _subRefreshTimer.Interval = TimeSpan.FromMilliseconds(400);
                _subRefreshTimer.Stop();
                _subRefreshTimer.Start();
            });
            w.Created += (_, _) => Changed();
            w.Deleted += (_, _) => Changed();
            w.Changed += (_, _) => Changed();
            w.Renamed += (_, _) => Changed();
            w.EnableRaisingEvents = true;
            _subWatcher = w;
            _subWatched = dir;
        }
        catch (Exception) { /* no change notifications here; the list still refreshes when reopened */ }
    }

    void StopSubWatching()
    {
        _subRefreshTimer?.Stop();
        _subWatcher?.Dispose();
        _subWatcher = null;
        _subWatched = null;
    }

    /// <summary>Leaves any sub-folder (the flyout is closing or showing something else).</summary>
    void ClearSubFolder()
    {
        _subPath.Clear();
        StopSubWatching();
        FlyoutBack.Visibility = Visibility.Collapsed;
        SortBar.Visibility = Visibility.Collapsed;
        FlyoutTitle.ToolTip = null;
    }

    /// <summary>Opens a file from a sub-folder with its usual app (or drills into a folder).</summary>
    void OpenEntry(ItemVM item, FrameworkElement? source)
    {
        if (FolderBrowser.FolderOf(item.Path) is string dir) { OpenSubFolder(item, dir, source); return; }
        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            if (ColumnLayout) CloseFlyout();
            Launched?.Invoke();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Exception ex) { Alert($"Couldn't open {item.FileName}.\n\n{ex.Message}"); }
    }

    /// <summary>Right-click on a file or folder inside a sub-folder.</summary>
    void EntryMenu(ItemVM item, object sender, ContextMenuEventArgs e)
    {
        var entry = item.Entry!;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open", () => OpenEntry(item, sender as FrameworkElement)));
        if (entry.IsFolder) menu.Items.Add(Item("Open in Explorer", () => OpenInExplorer(entry.Path)));
        else menu.Items.Add(Item("Show in Explorer", () => SelectInExplorer(entry.Path)));
        menu.Items.Add(Item("Copy path", () => { try { Clipboard.SetText(entry.Path); } catch { } }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Add to shelf (pin)", () => PinPaths(new[] { entry.Path }), enabled: !IsPinnedAlready(entry.Path)));
        menu.Items.Add(Item("Rename…", () => RenameEntry(item)));
        menu.Items.Add(Item("Delete", () => DeleteEntry(item)));
        menu.Items.Add(Item("Properties", () => ShowProperties(entry.Path)));
        AddFolderCommands(menu);
        Open(menu, sender, e);
    }

    /// <summary>Right-click on empty space in an open sub-folder.</summary>
    void FlyoutBox_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (SubFolder is not string dir) return;
        e.Handled = true;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open in Explorer", () => OpenInExplorer(dir)));
        AddFolderCommands(menu);
        Open(menu, sender, e);
    }

    /// <summary>New folder and sort choices for the open sub-folder.</summary>
    void AddFolderCommands(ContextMenu menu)
    {
        if (SubFolder is not string dir) return;
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("New folder…", () => NewFolderIn(dir)));
        var sort = _settings.GetFolderSort(dir);
        var by = new MenuItem { Header = "Sort by" };
        foreach (var key in Enum.GetValues<FolderSortKey>())
        {
            var k = key;
            by.Items.Add(Item(key.ToString(), () => SetSubSort(dir, sort.Key == k ? sort : sort.Toggle(k)), check: sort.Key == key));
        }
        by.Items.Add(new Separator());
        by.Items.Add(Item("Descending", () => SetSubSort(dir, sort with { Descending = !sort.Descending }), check: sort.Descending));
        menu.Items.Add(by);
    }

    void NewFolderIn(string dir)
    {
        var name = Prompt("New folder", "Folder name:", "New folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        var path = Path.Combine(dir, Library.SafeFileName(name));
        if (Directory.Exists(path) || File.Exists(path)) { Alert($"There's already something called {Path.GetFileName(path)} here."); return; }
        try { Directory.CreateDirectory(path); }
        catch (Exception ex) { Alert($"Couldn't create {Path.GetFileName(path)}.\n\n{ex.Message}"); return; }
        if (SubFolder != null) RefreshSubInPlace(keepScroll: true); else Reload();
    }

    void RenameEntry(ItemVM item)
    {
        var entry = item.Entry!;
        var current = Path.GetFileName(entry.Path);
        var name = Prompt("Rename", "Name:", current);
        if (string.IsNullOrWhiteSpace(name) || name == current) return;
        try
        {
            var dest = Path.Combine(Path.GetDirectoryName(entry.Path)!, Library.SafeFileName(name));
            if (string.Equals(dest, entry.Path, StringComparison.OrdinalIgnoreCase))
            {
                // Case-only rename goes through a temporary name, which Windows requires.
                var tmp = entry.Path + ".renaming";
                if (entry.IsFolder) { Directory.Move(entry.Path, tmp); Directory.Move(tmp, dest); }
                else { File.Move(entry.Path, tmp); File.Move(tmp, dest); }
            }
            else if (Directory.Exists(dest) || File.Exists(dest)) { Alert($"There's already something called {Path.GetFileName(dest)} here."); return; }
            else if (entry.IsFolder) Directory.Move(entry.Path, dest);
            else File.Move(entry.Path, dest);
        }
        catch (Exception ex) { Alert($"Couldn't rename {current}.\n\n{ex.Message}"); return; }
        RefreshSubInPlace(keepScroll: true);
    }

    /// <summary>Sends a file to the Recycle Bin; a folder only after confirming, since everything inside goes too.</summary>
    void DeleteEntry(ItemVM item)
    {
        var entry = item.Entry!;
        try
        {
            if (entry.IsFolder)
            {
                if (!ConfirmFolderDelete(entry.Path, entry.Name)) return;
                RecycleFolder(entry.Path);
            }
            else Recycle(entry.Path);
        }
        catch (Exception ex) { Alert($"Couldn't delete {item.FileName}.\n\n{ex.Message}"); return; }
        RefreshSubInPlace(keepScroll: true);
    }

    bool ConfirmFolderDelete(string dir, string name)
    {
        int count = 0;
        try { count = Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).Take(100_000).Count(); } catch { }
        var what = count == 0 ? "It's empty." : $"Everything in it goes too: {count:N0} item{(count == 1 ? "" : "s")}.";
        DialogOpen?.Invoke(true);
        try
        {
            return MessageBox.Show(Window.GetWindow(this)!, $"Move the folder \"{name}\" to the Recycle Bin?\n\n{what}",
                "LaunchToaster", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
        }
        finally { DialogOpen?.Invoke(false); }
    }

    static void RecycleFolder(string dir) =>
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

    /// <summary>A new, empty folder inside a group: its files live in the library.</summary>
    void NewSubFolder(SectionVM group)
    {
        var name = Prompt("New sub-folder", $"Folder name (inside {group.Name}):", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        var path = Path.Combine(group.Path, Library.SafeFileName(name));
        if (Directory.Exists(path) || File.Exists(path)) { Alert($"{group.Name} already has something called {Path.GetFileName(path)}."); return; }
        try { Directory.CreateDirectory(path); Reload(); }
        catch (Exception ex) { Alert($"Couldn't create {Path.GetFileName(path)}.\n\n{ex.Message}"); }
    }

    /// <summary>A link to an existing folder (Screenshots, Downloads…) that opens inside the group, always up to date.</summary>
    void AddFolderLink(SectionVM group)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = $"Choose a folder to show in {group.Name}" };
        DialogOpen?.Invoke(true);
        bool ok;
        try { ok = dlg.ShowDialog(Window.GetWindow(this)) == true; }
        finally { DialogOpen?.Invoke(false); }
        if (!ok) return;
        try { Library.AddToSection(group.Path, dlg.FolderName); Reload(); }
        catch (Exception ex) { Alert($"Couldn't add {dlg.FolderName}.\n\n{ex.Message}"); }
    }

    /// <summary>
    /// Right-click on This PC, the Recycle Bin or another system icon in the Desktop group. They
    /// aren't files, so there's nothing to rename, move or delete.
    /// </summary>
    void ShellItemMenu(ItemVM item, object sender, ContextMenuEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open", () => Launch(item)));
        if (item.Path.Equals(DesktopShellItems.PathOf(DesktopShellItems.RecycleBin), StringComparison.OrdinalIgnoreCase))
            menu.Items.Add(Item("Empty Recycle Bin", EmptyRecycleBin));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Add to shelf (pin)", () => PinPaths(new[] { item.Path }),
            enabled: PinnedSection?.Items.Any(i => i.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)) != true));
        if (DesktopIconsItem() is { } icons) { menu.Items.Add(new Separator()); menu.Items.Add(icons); }
        Open(menu, sender, e);
    }

    /// <summary>Windows asks to confirm and shows its own progress; LaunchToaster only starts it.</summary>
    void EmptyRecycleBin()
    {
        CloseFlyout();
        var owner = Window.GetWindow(this) is { } w ? new System.Windows.Interop.WindowInteropHelper(w).Handle : IntPtr.Zero;
        DialogOpen?.Invoke(true);
        try { Native.SHEmptyRecycleBin(owner, null, 0); }
        catch (Exception ex) { Diagnostics.Log($"Empty Recycle Bin failed: {ex.Message}"); }
        finally { DialogOpen?.Invoke(false); }
    }

    /// <summary>Right-click on a sub-folder (a real folder or a folder link) in a group.</summary>
    void GroupFolderMenu(ItemVM item, string dir, object sender, ContextMenuEventArgs e)
    {
        bool isLink = !Directory.Exists(item.Path);
        var menu = new ContextMenu();
        if (item.Section.IsDesktop)
        {
            // Clicking a desktop folder opens Explorer, so browsing in the flyout is the extra here.
            menu.Items.Add(Item("Open in Explorer", () => { OpenInExplorer(dir); CloseFlyout(); }));
            menu.Items.Add(Item("Show contents here", () => OpenSubFolder(item, dir, sender as FrameworkElement)));
        }
        else
        {
            menu.Items.Add(Item("Open", () => OpenSubFolder(item, dir, sender as FrameworkElement)));
            menu.Items.Add(Item("Open in Explorer", () => OpenInExplorer(dir)));
        }
        menu.Items.Add(new Separator());
        if (item.Section.IsPinned)
            menu.Items.Add(Item("Remove from shelf (unpin)", () => Unpin(item)));
        else
            menu.Items.Add(Item("Add to shelf (pin)", () => PinPaths(new[] { item.Path }), enabled: !IsPinnedAlready(item.Path)));
        var move = new MenuItem { Header = "Move to" };
        foreach (var s in _sections.Where(s => !s.IsVirtual && !s.IsPinned && s != item.Section))
        {
            var dest = s;
            move.Items.Add(Item(s.Name, () => MoveItem(item, dest)));
        }
        menu.Items.Add(move);
        menu.Items.Add(Item("Rename…", () => RenameItem(item)));
        if (isLink) menu.Items.Add(Item("Change icon…", () => ChangeItemIcon(item)));
        menu.Items.Add(new Separator());
        if (isLink)
            menu.Items.Add(Item("Remove link", () => RemoveItem(item)));
        else
            menu.Items.Add(Item("Delete folder…", () =>
            {
                if (!ConfirmFolderDelete(item.Path, item.Name)) return;
                try { RecycleFolder(item.Path); Reload(); }
                catch (Exception ex) { Alert($"Couldn't delete {item.Name}.\n\n{ex.Message}"); }
            }));
        Open(menu, sender, e);
    }

    // ---------- search, mode and menu buttons that appear on hover ----------

    DispatcherTimer? _chromeShowTimer;
    DispatcherTimer? _chromeHideTimer;
    bool _chromeShown = true;

    /// <summary>Column layout with the setting on: the buttons stay hidden until the cursor rests on the shelf.</summary>
    bool ChromeOnHover => ColumnLayout && _settings.HoverShowsButtons;

    /// <summary>Shows or hides the column's buttons to match the setting (and whether the cursor is on the shelf).</summary>
    public void UpdateChrome()
    {
        _chromeShowTimer?.Stop();
        _chromeHideTimer?.Stop();
        SetChromeShown(!ChromeOnHover || ChromeHeld());
    }

    internal void SetChromeShown(bool shown)
    {
        _chromeShown = shown;
        // Hidden, not collapsed: the column keeps its place instead of jumping when they appear.
        foreach (var el in new FrameworkElement[] { ColumnSearchButton, ColumnBottom })
        {
            el.Opacity = shown ? 1 : 0;
            el.IsHitTestVisible = shown;
        }
    }

    /// <summary>Something still needs the buttons: the cursor, an open menu, or keyboard focus on them.</summary>
    bool ChromeHeld() =>
        IsMouseOver || (Flyout.IsOpen && FlyoutBox.IsMouseOver) || MenusOpen()
        || ColumnSearchButton.IsKeyboardFocusWithin || ColumnBottom.IsKeyboardFocusWithin;

    void Chrome_MouseEnter(object sender, MouseEventArgs e)
    {
        _chromeHideTimer?.Stop();
        if (!ChromeOnHover || _chromeShown) return;
        _chromeShowTimer ??= NewTimer(() =>
        {
            _chromeShowTimer!.Stop();
            if (ChromeOnHover && (IsMouseOver || (Flyout.IsOpen && FlyoutBox.IsMouseOver))) SetChromeShown(true);
        });
        _chromeShowTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(100, _settings.HandleHoverMs));
        _chromeShowTimer.Stop();
        _chromeShowTimer.Start();
    }

    void Chrome_MouseLeave(object sender, MouseEventArgs e)
    {
        _chromeShowTimer?.Stop();
        if (!ChromeOnHover || !_chromeShown) return;
        _chromeHideTimer ??= NewTimer(() =>
        {
            if (!ChromeOnHover) { _chromeHideTimer!.Stop(); return; }
            if (ChromeHeld()) return;   // keep checking until nothing needs them
            _chromeHideTimer!.Stop();
            SetChromeShown(false);
        });
        _chromeHideTimer.Interval = TimeSpan.FromMilliseconds(LingerMs);
        _chromeHideTimer.Stop();
        _chromeHideTimer.Start();
    }

    DispatcherTimer NewTimer(Action tick)
    {
        var t = new DispatcherTimer();
        t.Tick += (_, _) => tick();
        return t;
    }

    public void OpenFolderByName(string name)
    {
        var s = _sections.FirstOrDefault(x => !x.IsVirtual && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (s != null) OpenFolder(s);
    }

    public void GoHome()
    {
        if (ColumnLayout) { CloseFlyout(); return; }
        var was = _openFolder;
        _openFolder = null;
        RefreshView();
        Scroller.ScrollToTop();
        if (was != null)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusFolder(was));
    }

    /// <summary>Esc: clear the search, else leave the open folder. False when there was nothing to back out of.</summary>
    public bool HandleEscape()
    {
        if (ColumnLayout)
        {
            if (!Flyout.IsOpen) return false;
            if (!SubFolderUp()) CloseFlyout();   // inside a sub-folder, Esc goes up one level first
            return true;
        }
        if (SearchBox.Text.Length > 0) { ClearSearch(); FocusSearch(); return true; }
        if (_openFolder != null) { GoHome(); return true; }
        return false;
    }

    /// <summary>Back to the home view with an empty search (used when a summoned shelf hides).</summary>
    public void ResetView()
    {
        StopHover();
        ClearSubFolder();
        UpdateChrome();
        _transient = false;
        _searchMode = false;
        Flyout.IsOpen = false;
        _openFolder = null;
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        else RefreshView();
        Scroller.ScrollToTop();
    }

    void Folder_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClick) { _suppressClick = false; return; }
        if ((sender as FrameworkElement)?.DataContext is SectionVM s) OpenFolder(s);
    }

    void Back_Click(object sender, RoutedEventArgs e) => GoHome();

    void BackBar_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(ItemFormat)) { _backTimer.Stop(); _backTimer.Start(); }
    }

    void BackBar_DragLeave(object sender, DragEventArgs e) => _backTimer.Stop();

    void Folder_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearDropMarkers();
        e.Effects = DragDropEffects.None;
        if ((sender as FrameworkElement)?.DataContext is not SectionVM folder) return;
        if (e.Data.GetData(SectionFormat) is string dragged)
        {
            if (OrderableSections().Contains(folder.Name) && folder.Name != dragged)
            {
                folder.SectionDropBefore = true;
                e.Effects = DragDropEffects.Move;
            }
            return;
        }
        if (!folder.IsVirtual && (e.Data.GetDataPresent(ItemFormat) || HasDroppedApps(e.Data)))
        {
            folder.IsDropTarget = true;
            e.Effects = AcceptEffect(e);
        }
    }

    /// <summary>Dropping on a folder tile files the app (or dropped files) at the end of that group.</summary>
    void Folder_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearDropMarkers();
        if ((sender as FrameworkElement)?.DataContext is not SectionVM folder) return;
        try
        {
            if (e.Data.GetData(SectionFormat) is string dragged) { MoveSectionBefore(dragged, folder); return; }
            if (e.Data.GetData(ItemFormat) is string path)
            {
                var fromDir = Path.GetDirectoryName(path)!;
                if (folder.Holds(fromDir)) return;
                var fromSection = _sections.FirstOrDefault(s => !s.IsVirtual && s.Holds(fromDir));
                var dest = Library.MoveToSection(path, folder.Path);
                _usage.Rename(path, dest);
                if (fromSection != null)
                    _settings.SetItemOrder(fromSection.SettingsKey, fromSection.Items.Select(i => i.FileName)
                        .Where(n => !n.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)).ToList());
                AppendToOrder(folder, Path.GetFileName(dest));
            }
            else if (DroppedApps(e.Data) is { Length: > 0 } files)
            {
                foreach (var f in files) AppendToOrder(folder, Path.GetFileName(Library.AddToSection(folder.Path, f)));
            }
            SaveSettings();
            Reload();
        }
        catch (Exception ex)
        {
            Alert($"Couldn't add that to {folder.Name}.\n\n{ex.Message}");
            Reload();
        }
    }

    /// <summary>Keeps a custom-ordered group's order intact when something new lands at its end.</summary>
    void AppendToOrder(SectionVM section, string fileName)
    {
        var order = _settings.GetItemOrder(section.SettingsKey);
        if (order.Count == 0) return;   // alphabetical group: nothing to maintain
        var list = section.Items.Select(i => i.FileName).ToList();
        list.Add(fileName);
        _settings.SetItemOrder(section.SettingsKey, list);
    }

    bool FocusFolder(string settingsKey)
    {
        foreach (var b in Buttons(FolderList))
            if (b.DataContext is SectionVM s && s.SettingsKey == settingsKey) { b.Focus(); b.BringIntoView(); return true; }
        return false;
    }

    SectionVM Configure(SectionVM vm)
    {
        vm.IsCollapsed = _settings.IsCollapsed(vm.SettingsKey);
        vm.NamesEnabled = _settings.ShowNames;
        var custom = _settings.GetSectionIconSize(vm.SettingsKey);
        vm.HasSizeOverride = custom.HasValue;
        vm.IconSize = vm.IsPinned ? _settings.ShelfIconSize : custom ?? _settings.IconSize;
        vm.View = ViewFor(vm);
        return vm;
    }

    /// <summary>Flags shortcuts whose app is gone. Runs off the UI thread: it touches the disk for every item.</summary>
    void CheckBrokenAsync(int generation)
    {
        var items = _sections.Where(s => !s.IsVirtual).SelectMany(s => s.Items).ToList();
        var recentCopies = _sections.Where(s => s.IsVirtual).SelectMany(s => s.Items).ToList();
        Task.Run(() => items.Where(i => Library.IsBroken(i.Path)).Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase))
            .ContinueWith(t =>
            {
                if (t.IsFaulted || generation != _reloadGeneration) return;
                foreach (var i in items.Concat(recentCopies)) i.IsBroken = t.Result.Contains(i.Path);
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void StartWatching()
    {
        try
        {
            _watcher = new FileSystemWatcher(_settings.LibraryPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
            };
            void Changed(string path) => Dispatcher.BeginInvoke(() =>
            {
                // Files inside a group's sub-folders don't change the shelf; the open sub-folder has its own watcher.
                var rel = Path.GetRelativePath(_settings.LibraryPath, path);
                if (rel.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length > 2) return;
                IconLoader.Forget(path);
                _reloadTimer.Stop();
                _reloadTimer.Start();
            });
            _watcher.Created += (_, e) => Changed(e.FullPath);
            _watcher.Deleted += (_, e) => Changed(e.FullPath);
            // A folder's own "changed" event only means something inside it was written (a document
            // saved in a sub-folder); that doesn't change the shelf, and reloading for it churns.
            _watcher.Changed += (_, e) => { if (!Directory.Exists(e.FullPath)) Changed(e.FullPath); };
            _watcher.Renamed += (_, e) => Changed(e.FullPath);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception)
        {
            // Library on a drive without change notifications: Reload still works.
        }
        WatchDesktop();
    }

    public void RestartWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
        foreach (var w in _desktopWatchers) w.Dispose();
        _desktopWatchers.Clear();
        if (!_offscreen) StartWatching();
    }

    readonly List<FileSystemWatcher> _desktopWatchers = new();

    /// <summary>The Desktop group follows the desktop: anything added, removed or renamed there shows up.</summary>
    void WatchDesktop()
    {
        if (!_settings.ShowDesktopGroup) return;
        foreach (var dir in Library.DesktopFolders())
        {
            try
            {
                var w = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                };
                void Changed(string path) => Dispatcher.BeginInvoke(() =>
                {
                    IconLoader.Forget(path);
                    _reloadTimer.Stop();
                    _reloadTimer.Start();
                });
                w.Created += (_, e) => Changed(e.FullPath);
                w.Deleted += (_, e) => Changed(e.FullPath);
                w.Renamed += (_, e) => Changed(e.FullPath);
                w.EnableRaisingEvents = true;
                _desktopWatchers.Add(w);
            }
            catch (Exception) { /* no change notifications for this folder; reloads still pick it up */ }
        }
    }

    void QueueSave() { _saveTimer.Stop(); _saveTimer.Start(); }

    public void SaveSettings()
    {
        if (_offscreen) return;
        try { _settings.Save(); } catch (Exception) { /* settings folder unwritable; keep running */ }
    }

    public void UpdateModeButton()
    {
        bool docked = _settings.Mode == DockMode.Docked;
        ModeButton.Content = docked ? "" : "";
        var tip = docked
            ? "Docked. Click to switch to summoned (hotkey or screen edge)."
            : "Summoned. Click to dock it to the screen edge.";
        ModeButton.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(ModeButton, tip);
        ColumnModeButton.Content = ModeButton.Content;
        ColumnModeButton.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(ColumnModeButton, tip);
    }

    // ---------- search ----------

    public string SearchText
    {
        get => SearchBox.Text;
        set => SearchBox.Text = value;
    }

    void ShowSearchBox(bool show)
    {
        SearchArea.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    void SearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();

    /// <summary>An empty search box folds back into the magnifier button when focus leaves it.</summary>
    void SearchBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!ColumnLayout && SearchBox.Text.Length == 0) ShowSearchBox(false);
    }

    /// <summary>Gives the shelf keyboard focus without opening search; typing then opens it.</summary>
    public void FocusShelf()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Focus();
        Keyboard.Focus(this);
    }

    DispatcherTimer? _searchIdle;

    /// <summary>Search closes by itself after a quiet spell (no typing, cursor not over it).</summary>
    void RestartSearchIdle()
    {
        if (_searchIdle == null)
        {
            _searchIdle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _searchIdle.Tick += (_, _) =>
            {
                bool searching = _searchMode || SearchBox.Text.Length > 0;
                if (!searching) { _searchIdle.Stop(); return; }
                if (FlyoutBox.IsMouseOver || IsMouseOver && !ColumnLayout) return;   // still being looked at
                _searchIdle.Stop();
                if (ColumnLayout) CloseFlyout();
                else { ClearSearch(); ShowSearchBox(false); }
            };
        }
        _searchIdle.Stop();
        _searchIdle.Start();
    }

    public void FocusSearch()
    {
        RestartSearchIdle();
        if (ColumnLayout && !_searchMode)
        {
            _searchMode = true;
            _openFolder = null;
            RefreshView();   // opens the flyout in search mode
        }
        ShowSearchBox(true);
        void Focus()
        {
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            SearchBox.CaretIndex = SearchBox.Text.Length;
        }
        Focus();
        // A just-opened flyout isn't ready for focus until it has rendered.
        if (ColumnLayout) Dispatcher.BeginInvoke(DispatcherPriority.Input, Focus);
    }

    public void ClearSearch() => SearchBox.Text = "";

    void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!ColumnLayout)
        {
            if (SearchBox.Text.Length > 0) ShowSearchBox(true);
            else if (!SearchBox.IsKeyboardFocused) ShowSearchBox(false);
        }
        else if (SearchBox.Text.Length > 0) _searchMode = true;
        if (_searchMode || SearchBox.Text.Length > 0) RestartSearchIdle();
        RefreshView();
    }

    /// <summary>The top search result (what Enter launches), or null.</summary>
    ItemVM? BestMatch() => SearchBox.Text.Trim().Length == 0 ? null
        : (ColumnLayout ? _flyout : _inline).FirstOrDefault()?.Items.FirstOrDefault();

    void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            // Enter launches the top match; with nothing to launch it just closes the search.
            if (BestMatch() is { } best) Launch(best, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
            else if (ColumnLayout) CloseFlyout();
            else { ClearSearch(); ShowSearchBox(false); }
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            e.Handled = FocusTile(_ => true) || Buttons(FolderList).FirstOrDefault()?.Focus() == true;
        }
        else if (e.Key == Key.Back && SearchBox.Text.Length == 0 && _openFolder != null)
        {
            GoHome();
            e.Handled = true;
        }
    }

    /// <summary>Typing anywhere in the panel goes to the search box.</summary>
    void Panel_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (SearchBox.IsKeyboardFocusWithin || string.IsNullOrWhiteSpace(e.Text) || e.Text.Any(char.IsControl)) return;
        FocusSearch();
        SearchBox.Text += e.Text;
        SearchBox.CaretIndex = SearchBox.Text.Length;
        e.Handled = true;
    }

    /// <summary>Arrow keys move between tiles (geometrically); Up from the top row returns to search.</summary>
    void Panel_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SearchBox.IsKeyboardFocusWithin || Keyboard.FocusedElement is not FrameworkElement fe) return;
        var dir = e.Key switch
        {
            Key.Up => FocusNavigationDirection.Up,
            Key.Down => FocusNavigationDirection.Down,
            Key.Left => FocusNavigationDirection.Left,
            Key.Right => FocusNavigationDirection.Right,
            _ => (FocusNavigationDirection?)null,
        };
        if (dir == null)
        {
            if (e.Key == Key.Back && SearchBox.Text.Length > 0)
            {
                FocusSearch();
                SearchBox.Text = SearchBox.Text[..^1];
                SearchBox.CaretIndex = SearchBox.Text.Length;
                e.Handled = true;
            }
            else if (e.Key == Key.Back && _openFolder != null)
            {
                if (!SubFolderUp()) GoHome();
                e.Handled = true;
            }
            return;
        }
        if (dir == FocusNavigationDirection.Left && Keyboard.Modifiers == ModifierKeys.Alt && _openFolder != null)
        {
            if (!SubFolderUp()) GoHome();
            e.Handled = true;
            return;
        }
        if (fe.PredictFocus(dir.Value) is UIElement next && next.IsVisible && (IsAncestorOf(next) || FlyoutBox.IsAncestorOf(next)))
            next.Focus();
        else if (dir == FocusNavigationDirection.Up)
            FocusSearch();
        e.Handled = true;
    }

    bool FocusTile(Func<ItemVM, bool> match)
    {
        foreach (var button in Buttons(ColumnLayout && Flyout.IsOpen ? FlyoutList : SectionsList))
            if (button.DataContext is ItemVM vm && vm.IsVisible && match(vm) && button.IsVisible)
            {
                button.Focus();
                button.BringIntoView();
                return true;
            }
        return false;
    }

    /// <summary>Buttons under <paramref name="root"/> in visual (reading) order.</summary>
    /// <summary>
    /// On screen and not hidden. Off-screen renders have no window, so IsVisible is always false
    /// there; laid-out, not-collapsed elements count as shown instead.
    /// </summary>
    static bool Shown(UIElement e) =>
        e.IsVisible || (PresentationSource.FromVisual(e) == null && e.Visibility == Visibility.Visible && e.RenderSize.Height > 0);

    static IEnumerable<Button> Buttons(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = n - 1; i >= 0; i--)
            {
                var child = VisualTreeHelper.GetChild(d, i);
                if (child is Button b && b.DataContext is ItemVM or SectionVM && Shown(b)) yield return b;
                else stack.Push(child);
            }
        }
    }

    // ---------- icon size ----------

    /// <summary>
    /// Ctrl+wheel resizes what's under the cursor: over the shelf, the shelf's icons; over an open
    /// group, that group's icons. Ctrl+Shift+wheel over a group changes the default for all groups.
    /// </summary>
    void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        e.Handled = true;
        double step = e.Delta > 0 ? 4 : -4;
        bool overGroup = sender == FlyoutScroller || (!ColumnLayout && (_openFolder != null || SearchBox.Text.Length > 0));
        if (!overGroup) { SetShelfSize(_settings.ShelfIconSize + step); return; }
        if (SubFolder != null)
        {
            // Sub-folder lists share one size.
            _settings.FolderIconSize = ShelfSettings.ClampIcon(_settings.FolderIconSize + step);
            UpdateIconResolution();
            QueueSave();
            RefreshSubInPlace(keepScroll: true);
            return;
        }
        var section = SectionFrom(e.OriginalSource);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || section == null || section.IsVirtual)
            SetGlobalSize(_settings.IconSize + step);
        else
            SetSectionSize(section, section.IconSize + step);
    }

    /// <summary>
    /// Loads icons at a resolution that suits the largest size in use on this screen; reloads them
    /// when that crosses into (or out of) the large sizes above 64 px.
    /// </summary>
    void UpdateIconResolution(bool reload = true)
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double largest = new[] { _settings.ShelfIconSize, _settings.IconSize }.Concat(_settings.SectionIconSizes.Values).Max();
        IconLoader.SetEntryPixelSize(_settings.FolderIconSize * dpi);
        if (IconLoader.SetPixelSize(largest * dpi) && reload)
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Reload);
    }

    /// <summary>Size of the shelf's own icons: pinned apps and group icons.</summary>
    public void SetShelfSize(double size)
    {
        _settings.ShelfIconSize = ShelfSettings.ClampIcon(size);
        UpdateIconResolution();
        foreach (var s in _sections.Where(s => s.IsPinned)) s.IconSize = _settings.ShelfIconSize;
        double folder = FolderSize;
        FolderMinCell = GridMath.MinCellWidth(folder, labels: _settings.ShowNames);
        foreach (var s in _sections) s.FolderSize = folder;
        SizeColumnButtons();
        QueueSave();
        if (ColumnLayout) WidthChanged?.Invoke();
    }

    /// <summary>Default icon size inside groups (groups with their own size keep it).</summary>
    public void SetGlobalSize(double size)
    {
        _settings.IconSize = ShelfSettings.ClampIcon(size);
        UpdateIconResolution();
        foreach (var s in _sections.Concat(_inline).Concat(_flyout).Where(s => !s.HasSizeOverride && !s.IsPinned))
            s.IconSize = _settings.IconSize;
        QueueSave();
        if (ColumnLayout && Flyout.IsOpen) RefreshView();
    }

    void SetSectionSize(SectionVM section, double? size)
    {
        _settings.SetSectionIconSize(section.SettingsKey, size);
        UpdateIconResolution();
        section.HasSizeOverride = size.HasValue;
        section.IconSize = size.HasValue ? ShelfSettings.ClampIcon(size.Value) : _settings.IconSize;
        QueueSave();
        if (ColumnLayout && Flyout.IsOpen) RefreshView();
    }

    /// <summary>A group's layout: its own choice, else names-or-not from the global setting.</summary>
    GroupView ViewFor(SectionVM s)
    {
        var fallback = _settings.ShowNames ? GroupView.NamedIcons : GroupView.Icons;
        if (s.IsPinned || s.IsVirtual) return fallback;
        return _settings.GetGroupStyle(s.SettingsKey)?.View ?? fallback;
    }

    void SetGroupView(SectionVM s, GroupView? view)
    {
        var st = _settings.GetGroupStyle(s.SettingsKey) ?? new GroupStyle();
        st.View = view;
        _settings.SetGroupStyle(s.SettingsKey, st);
        SaveSettings();
        s.View = ViewFor(s);
        if (ColumnLayout && Flyout.IsOpen) RefreshView();
    }

    static SectionVM? SectionFrom(object source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement fe)
            {
                if (fe.DataContext is SectionVM s) return s;
                if (fe.DataContext is ItemVM i) return i.Section;
            }
        }
        return null;
    }

    static T? DataFrom<T>(object? source) where T : class
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is FrameworkElement { DataContext: T t }) return t;
        return null;
    }

    // ---------- launching ----------

    void Launch(ItemVM item, bool asAdmin = false)
    {
        if (item.IsBroken)
        {
            Alert($"{item.Name} points to an app that's no longer there (it was probably uninstalled or moved).\n\nRight-click it to remove it from the shelf.");
            return;
        }
        try
        {
            // This PC and the other system icons open through Explorer, as from the desktop.
            bool shellItem = DesktopShellItems.IsShellPath(item.Path);
            var psi = shellItem
                ? new ProcessStartInfo("explorer.exe", "shell:" + item.Path) { UseShellExecute = true }
                : new ProcessStartInfo(item.Path) { UseShellExecute = true };
            if (asAdmin && !shellItem) psi.Verb = "runas";
            Process.Start(psi);
            _usage.RecordLaunch(item.Path);
            if (ColumnLayout) CloseFlyout(); else ClearSearch();
            Launched?.Invoke();
            // Refresh Recent once things settle; the launch itself shouldn't wait for it.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Reload);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The UAC prompt was canceled.
        }
        catch (Exception ex)
        {
            Alert($"Couldn't start {item.Name}.\n\n{ex.Message}");
        }
    }

    void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClick) { _suppressClick = false; return; }
        if ((sender as FrameworkElement)?.DataContext is not ItemVM item) return;
        if (item.IsEntry) { OpenEntry(item, sender as FrameworkElement); return; }
        // A sub-folder (or a link to a folder) opens inside the flyout; in the panel layout, in Explorer.
        // Folders on the desktop open in Explorer, as they would from the desktop itself.
        if (ColumnLayout && FolderBrowser.FolderOf(item.Path) is string dir)
        {
            if (item.Section.IsDesktop) { OpenInExplorer(dir); CloseFlyout(); Launched?.Invoke(); return; }
            OpenSubFolder(item, dir, sender as FrameworkElement);
            return;
        }
        Launch(item, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
    }

    void Tile_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = (sender as FrameworkElement)?.DataContext;
        _dragStart = e.GetPosition(this);
        _suppressClick = false;
    }

    bool DragThresholdPassed(MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return false;
        var d = e.GetPosition(this) - _dragStart;
        return Math.Abs(d.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(d.Y) >= SystemParameters.MinimumVerticalDragDistance;
    }

    void Tile_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not ItemVM item || !DragThresholdPassed(e)) return;
        _pressed = null;
        if (DesktopShellItems.IsShellPath(item.Path)) return;   // This PC and the like aren't files to drag anywhere
        _suppressClick = true;
        ((UIElement)sender).ReleaseMouseCapture();
        var data = new DataObject();
        // A file from a sub-folder drags out as a plain file (to Explorer, a chat, a group) and is
        // never moved into the library the way a shelf app is.
        if (!item.IsEntry) data.SetData(ItemFormat, item.Path);
        data.SetFileDropList(new System.Collections.Specialized.StringCollection { item.Path });
        try
        {
            // Copy only: dragging out to Explorer or the desktop leaves the shelf intact.
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy);
        }
        finally
        {
            ClearDropMarkers();
        }
    }

    // ---------- drag and drop ----------

    void ClearDropMarkers()
    {
        foreach (var s in _sections)
        {
            s.IsDropTarget = false;
            s.SectionDropBefore = false;
            foreach (var i in s.Items) i.Marker = InsertMarker.None;
        }
    }

    /// <summary>Where a drop at the cursor would land: the tile under it (and which side), or the end.</summary>
    static (ItemVM? Anchor, InsertMarker Side) DropPosition(DragEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
        {
            if (d is Button { DataContext: ItemVM vm } b)
            {
                var p = e.GetPosition(b);
                return (vm, p.X < b.ActualWidth / 2 ? InsertMarker.Before : InsertMarker.After);
            }
        }
        return (null, InsertMarker.None);
    }

    void Section_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var section = (sender as FrameworkElement)?.DataContext as SectionVM;
        ClearDropMarkers();
        e.Effects = DragDropEffects.None;
        if (section == null) return;

        if (e.Data.GetDataPresent(SectionFormat))
        {
            var dragged = e.Data.GetData(SectionFormat) as string;
            if (!section.IsVirtual && !section.IsPinned && !section.IsRoot && section.Name != dragged)
            {
                section.SectionDropBefore = true;
                e.Effects = DragDropEffects.Move;
            }
            return;
        }

        bool files = e.Data.GetDataPresent(ItemFormat) || HasDroppedApps(e.Data);
        if (!files) NoteUnknownDrag(e.Data);
        if (!files || section.IsVirtual) return;
        e.Effects = AcceptEffect(e);
        section.IsDropTarget = true;
        var (anchor, side) = DropPosition(e);
        if (anchor != null && anchor.Section == section) anchor.Marker = side;
    }

    void Section_DragLeave(object sender, DragEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SectionVM s) { s.IsDropTarget = false; s.SectionDropBefore = false; }
    }

    /// <summary>
    /// Scrolls while dragging near the top or bottom edge (even over groups, hence handledEventsToo),
    /// and anywhere not over a group accepts the drop as "put this on the shelf".
    /// </summary>
    void Scroller_DragOver(object sender, DragEventArgs e)
    {
        var y = e.GetPosition(Scroller).Y;
        const double zone = 36;
        if (y < zone) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - (zone - y) / 2);
        else if (y > Scroller.ActualHeight - zone) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + (y - (Scroller.ActualHeight - zone)) / 2);

        if (e.Handled || !IsHomeView) return;
        if (e.Data.GetDataPresent(ItemFormat) || HasDroppedApps(e.Data))
        {
            ClearDropMarkers();
            e.Effects = AcceptEffect(e);
            e.Handled = true;
        }
    }

    /// <summary>The shelf's own view is showing (not an open group in place, not search results).</summary>
    bool IsHomeView => ColumnLayout || (_openFolder == null && SearchBox.Text.Length == 0);

    void Scroller_Drop(object sender, DragEventArgs e)
    {
        if (e.Handled || !IsHomeView) return;
        e.Handled = true;
        ClearDropMarkers();
        var paths = e.Data.GetData(ItemFormat) is string p ? new[] { p }
            : DroppedApps(e.Data);
        PinPaths(paths);
    }

    /// <summary>
    /// Something from outside LaunchToaster that can be added: files from Explorer or the desktop,
    /// or apps from the Apps folder (shell:AppsFolder), which arrive as shell items with no file.
    /// </summary>
    static bool HasDroppedApps(IDataObject data)
    {
        try { return data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(ShellDrop.IdListFormat); }
        catch (Exception) { return false; }
    }

    /// <summary>The paths of what's being dropped, in the forms <see cref="Library.AddToSection"/> takes.</summary>
    static string[] DroppedApps(IDataObject data)
    {
        try
        {
            if (data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) return files;
            if (data.GetData(ShellDrop.IdListFormat) is MemoryStream ids) return ShellDrop.Paths(ids.ToArray()).ToArray();
        }
        catch (Exception ex) { Diagnostics.Log("Drop: couldn't read what was dropped: " + ex.Message); }
        return Array.Empty<string>();
    }

    /// <summary>Copy when the source allows it; some (like the Apps folder) only offer a link.</summary>
    static DragDropEffects AcceptEffect(DragEventArgs e) =>
        e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
        : DragDropEffects.None;

    string _lastUnknownDrag = "";

    /// <summary>Logs the formats of a drag the shelf turned down (once per kind), so a source that doesn't work can be looked into.</summary>
    void NoteUnknownDrag(IDataObject data)
    {
        try
        {
            var formats = string.Join(", ", data.GetFormats(false));
            if (formats == _lastUnknownDrag) return;
            _lastUnknownDrag = formats;
            Diagnostics.Log("Drop: turned down a drag offering " + (formats.Length == 0 ? "nothing" : formats));
        }
        catch (Exception) { }
    }

    SectionVM? PinnedSection => _sections.FirstOrDefault(s => s.IsPinned);

    /// <summary>True if a shortcut to the same app (or with the same name) is already pinned.</summary>
    bool IsPinnedAlready(string path)
    {
        if (PinnedSection is not { } pinned) return false;
        if (path.StartsWith(ShellDrop.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var appId = path[ShellDrop.AppsFolderPrefix.Length..];
            return pinned.Items.Any(i => string.Equals(ShellLink.ReadAppId(i.Path), appId, StringComparison.OrdinalIgnoreCase));
        }
        var name = Path.GetFileName(path);
        var target = ShellLink.ReadTarget(path).Target;
        return pinned.Items.Any(i => i.FileName.Equals(name, StringComparison.OrdinalIgnoreCase)
                                     || (target.Length > 0 && ShellLink.ReadTarget(i.Path).Target.Equals(target, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Puts apps (library shortcuts, or any dropped/picked file) on the shelf. Shortcuts are copied, so the app stays in its group.</summary>
    public void PinPaths(IEnumerable<string> paths)
    {
        try
        {
            Library.EnsureExists(_settings.LibraryPath);
            var dir = Path.Combine(_settings.LibraryPath, Library.PinnedName);
            var order = _settings.GetItemOrder(Library.PinnedName);
            foreach (var path in paths)
            {
                if (IsPinnedAlready(path)) continue;
                var added = Library.AddToSection(dir, path);
                if (order.Count > 0) order.Add(Path.GetFileName(added));
            }
            if (order.Count > 0) _settings.SetItemOrder(Library.PinnedName, order);
            SaveSettings();
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't add that to the shelf.\n\n{ex.Message}"); }
    }

    /// <summary>"Add app to shelf…": pick a program, shortcut or file and pin it.</summary>
    public void AddAppToShelf()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add an app to the shelf",
            Filter = "Programs and shortcuts|*.exe;*.lnk;*.url;*.appref-ms;*.bat;*.cmd|All files|*.*",
            Multiselect = true,
            DereferenceLinks = false,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        DialogOpen?.Invoke(true);
        bool ok;
        try { ok = dlg.ShowDialog(Window.GetWindow(this)) == true; }
        finally { DialogOpen?.Invoke(false); }
        if (ok) PinPaths(dlg.FileNames);
    }

    /// <summary>
    /// "Add from Start…": pick apps from Start's list, Store apps included, and put them on the
    /// shelf or in a group. Start covers the shelf while it's open, so this stands in for dragging.
    /// </summary>
    public async void AddFromStart(SectionVM? into = null)
    {
        List<StartApp> apps;
        try { apps = await StartAppPicker.LoadAsync(); }
        catch (Exception ex) { Alert($"Couldn't read the apps in Start.\n\n{ex.Message}"); return; }
        if (apps.Count == 0) { Alert("Windows didn't list any apps in Start."); return; }

        var groups = _sections.Where(s => !s.IsVirtual && !s.IsPinned && !s.IsDesktop).ToList();
        var targets = new List<string> { "The shelf (pinned)" };
        targets.AddRange(groups.Select(g => g.Name));
        int initial = into != null && groups.IndexOf(into) is var i and >= 0 ? i + 1 : 0;

        DialogOpen?.Invoke(true);
        (List<StartApp> Apps, int Target)? picked;
        try { picked = StartAppPicker.Ask(Window.GetWindow(this), apps, targets, initial); }
        finally { DialogOpen?.Invoke(false); }
        if (picked is not { Apps.Count: > 0 } p) return;

        if (p.Target <= 0) { PinPaths(p.Apps.Select(a => a.Source)); return; }
        var group = groups[p.Target - 1];
        try
        {
            foreach (var app in p.Apps) AppendToOrder(group, Path.GetFileName(Library.AddToSection(group.Path, app.Source)));
            SaveSettings();
            Reload();
        }
        catch (Exception ex)
        {
            Alert($"Couldn't add that to {group.Name}.\n\n{ex.Message}");
            Reload();
        }
    }

    /// <summary>Takes an app off the shelf. If it isn't also in a group, it's kept in Unsorted rather than lost.</summary>
    void Unpin(ItemVM item)
    {
        try
        {
            var target = ShellLink.ReadTarget(item.Path).Target;
            bool elsewhere = _sections.Where(s => !s.IsVirtual && !s.IsPinned).SelectMany(s => s.Items)
                .Any(i => i.FileName.Equals(item.FileName, StringComparison.OrdinalIgnoreCase)
                          || (target.Length > 0 && ShellLink.ReadTarget(i.Path).Target.Equals(target, StringComparison.OrdinalIgnoreCase)));
            if (elsewhere) Recycle(item.Path);
            else Library.MoveToSection(item.Path, _settings.LibraryPath);
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't unpin {item.Name}.\n\n{ex.Message}"); }
    }

    void Section_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var section = (sender as FrameworkElement)?.DataContext as SectionVM;
        var (anchor, side) = DropPosition(e);
        ClearDropMarkers();
        if (section == null || section.IsVirtual && !e.Data.GetDataPresent(SectionFormat)) return;

        try
        {
            if (e.Data.GetData(SectionFormat) is string draggedSection)
            {
                MoveSectionBefore(draggedSection, section);
                return;
            }

            // Index in the target section's current order where new items go.
            var names = section.Items.Select(i => i.FileName).ToList();
            int index = anchor != null && anchor.Section == section
                ? names.FindIndex(n => n.Equals(anchor.FileName, StringComparison.OrdinalIgnoreCase)) + (side == InsertMarker.After ? 1 : 0)
                : names.Count;

            var added = new List<string>();
            if (e.Data.GetData(ItemFormat) is string path)
            {
                var fromDir = Path.GetDirectoryName(path)!;
                var fromSection = _sections.FirstOrDefault(s => !s.IsVirtual && s.Holds(fromDir));
                var name = Path.GetFileName(path);
                if (fromSection == section)
                {
                    int old = names.FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (old >= 0) { names.RemoveAt(old); if (old < index) index--; }
                    added.Add(name);
                }
                else if (section.IsPinned)
                {
                    // Pinning keeps the app in its group too.
                    if (!IsPinnedAlready(path)) added.Add(Path.GetFileName(Library.AddToSection(section.Path, path)));
                }
                else
                {
                    var dest = Library.MoveToSection(path, section.Path);
                    _usage.Rename(path, dest);
                    added.Add(Path.GetFileName(dest));
                    if (fromSection != null)
                        _settings.SetItemOrder(fromSection.SettingsKey, fromSection.Items.Select(i => i.FileName).Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList());
                }
            }
            else if (DroppedApps(e.Data) is { Length: > 0 } files)
            {
                foreach (var f in files) added.Add(Path.GetFileName(Library.AddToSection(section.Path, f)));
            }

            names.InsertRange(Math.Clamp(index, 0, names.Count), added);
            _settings.SetItemOrder(section.SettingsKey, names);
            SaveSettings();
            Reload();
        }
        catch (Exception ex)
        {
            Alert($"Couldn't add that to {section.Name}.\n\n{ex.Message}");
            Reload();
        }
    }

    // ---------- section header ----------

    void Header_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClick) { _suppressClick = false; return; }
        if ((sender as FrameworkElement)?.DataContext is not SectionVM s || s.Searching) return;
        s.IsCollapsed = !s.IsCollapsed;
        _settings.SetCollapsed(s.SettingsKey, s.IsCollapsed);
        QueueSave();
    }

    void Header_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = (sender as FrameworkElement)?.DataContext;
        _dragStart = e.GetPosition(this);
        _suppressClick = false;
    }

    void Header_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not SectionVM s || !DragThresholdPassed(e)) return;
        _pressed = null;
        if (s.IsVirtual || s.IsPinned || s.IsRoot) return;
        _suppressClick = true;
        ((UIElement)sender).ReleaseMouseCapture();
        try { DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(SectionFormat, s.Name), DragDropEffects.Move); }
        finally { ClearDropMarkers(); }
    }

    /// <summary>The user-orderable sections (everything but Pinned, Recent and Unsorted), in display order.</summary>
    List<string> OrderableSections() =>
        _sections.Where(x => !x.IsVirtual && !x.IsRoot && !x.IsPinned).Select(x => x.Name).ToList();

    void MoveSectionBefore(string dragged, SectionVM target)
    {
        var order = OrderableSections();
        if (!order.Remove(dragged)) return;
        int at = order.FindIndex(n => n == target.Name);
        order.Insert(at < 0 ? order.Count : at, dragged);
        _settings.SectionOrder = order;
        SaveSettings();
        Reload();
    }

    void MoveSection(SectionVM s, int delta)
    {
        var order = OrderableSections();
        int i = order.FindIndex(n => n == s.Name), j = i + delta;
        if (i < 0 || j < 0 || j >= order.Count) return;
        (order[i], order[j]) = (order[j], order[i]);
        _settings.SectionOrder = order;
        SaveSettings();
        Reload();
    }

    void Header_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is not SectionVM s) return;
        var menu = new ContextMenu();
        // Icon size inside this group (16–128 px), or the default for all groups.
        var size = new MenuItem { Header = s.IsPinned ? "Shelf icon size" : "Icon size in this group" };
        double current = s.IsPinned ? _settings.ShelfIconSize : s.IconSize;
        foreach (var px in new[] { 16.0, 24, 32, 40, 48, 56, 64, 0, 80, 96, 112, 128 })
        {
            if (px == 0) { size.Items.Add(new Separator()); continue; }   // past the everyday sizes
            var p = px;
            size.Items.Add(Item($"{p:0} px", () => { if (s.IsPinned) SetShelfSize(p); else SetSectionSize(s, p); },
                check: Math.Abs(current - p) < 0.5 && (s.IsPinned || s.HasSizeOverride)));
        }
        if (!s.IsPinned)
        {
            size.Items.Add(new Separator());
            size.Items.Add(Item($"Default ({_settings.IconSize:0} px)", () => SetSectionSize(s, null), check: !s.HasSizeOverride));
        }
        menu.Items.Add(size);

        if (!s.IsPinned && !s.IsVirtual)
        {
            var styleNow = _settings.GetGroupStyle(s.SettingsKey)?.View;
            var view = new MenuItem { Header = "Show apps as" };
            view.Items.Add(Item("Icons", () => SetGroupView(s, GroupView.Icons), check: styleNow == GroupView.Icons));
            view.Items.Add(Item("Icons with names", () => SetGroupView(s, GroupView.NamedIcons), check: styleNow == GroupView.NamedIcons));
            view.Items.Add(Item("List", () => SetGroupView(s, GroupView.List), check: styleNow == GroupView.List));
            view.Items.Add(new Separator());
            view.Items.Add(Item("Default", () => SetGroupView(s, null), check: styleNow == null));
            menu.Items.Add(view);
        }

        if (s.IsVirtual)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Clear recent", () => { _usage.Clear(); Reload(); }));
            menu.Items.Add(Item("Hide Recent", () => { _settings.ShowRecent = false; SaveSettings(); Reload(); }));
        }
        else
        {
            var order = OrderableSections();
            int index = order.IndexOf(s.Name);
            bool movable = index >= 0;
            if (!s.IsPinned)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("Change icon…", () => ChangeGroupIcon(s)));
                menu.Items.Add(Item("Show apps on the tile", () =>
                {
                    var st = _settings.GetGroupStyle(s.SettingsKey) ?? new GroupStyle();
                    st.Preview = !s.UsePreview;
                    _settings.SetGroupStyle(s.SettingsKey, st);
                    SaveSettings();
                    StyleGroup(s);
                    if (s.UsePreview) EnsureIcons(s.Preview);
                }, check: s.UsePreview));
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Move up", () => MoveSection(s, -1), enabled: movable && index > 0));
            menu.Items.Add(Item("Move down", () => MoveSection(s, +1), enabled: movable && index < order.Count - 1));
            menu.Items.Add(Item("Sort A to Z", () => { _settings.SetItemOrder(s.SettingsKey, new()); SaveSettings(); Reload(); },
                enabled: _settings.GetItemOrder(s.SettingsKey).Count > 0));
            if (!s.IsPinned && !s.IsRoot)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("New sub-folder…", () => NewSubFolder(s)));
                if (!s.IsDesktop) menu.Items.Add(Item("Add apps from Start…", () => AddFromStart(s)));
                menu.Items.Add(Item("Add a folder link…", () => AddFolderLink(s)));
            }
            if (s.IsDesktop)
            {
                // The desktop itself can't be renamed or deleted from here; it can be hidden.
                menu.Items.Add(new Separator());
                if (DesktopIconsItem() is { } icons) menu.Items.Add(icons);
                menu.Items.Add(Item("Hide the Desktop group", () => { _settings.ShowDesktopGroup = false; SaveSettings(); RestartWatching(); Reload(); }));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("Open desktop folder", () => OpenInExplorer(s.Path)));
            }
            else
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("New section…", NewSection));
                menu.Items.Add(Item("Rename…", () => RenameSection(s), enabled: !s.IsRoot));
                menu.Items.Add(Item("Delete section", () => DeleteSection(s), enabled: !s.IsRoot && s.Items.Count == 0 && !s.IsPinned));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("Open folder", () => OpenInExplorer(s.Path)));
            }
        }
        Open(menu, sender, e);
    }

    /// <summary>Menu wording for Windows' own desktop icons (not the shelf's Desktop group).</summary>
    public static string DesktopIconsLabel(bool visible) =>
        visible ? "Hide icons on the Windows desktop" : "Show icons on the Windows desktop";

    /// <summary>The menu item that hides or shows the Windows desktop's icons, or null when the desktop can't be found.</summary>
    public MenuItem? DesktopIconsItem() =>
        DesktopIcons.Visible() is bool visible ? Item(DesktopIconsLabel(visible), ToggleDesktopIcons) : null;

    /// <summary>Flips Windows' "Show desktop icons".</summary>
    public void ToggleDesktopIcons()
    {
        if (DesktopIcons.Visible() is not bool visible) { Alert("LaunchToaster couldn't find the Windows desktop. Is Explorer running?"); return; }
        SetDesktopIcons(!visible);
    }

    /// <summary>Shows or hides the Windows desktop's icons, and says so plainly if Windows wouldn't change it.</summary>
    public bool SetDesktopIcons(bool show)
    {
        bool ok = DesktopIcons.Set(show);
        Diagnostics.Log($"Windows desktop icons {(show ? "show" : "hide")}: {(ok ? "done" : "Windows didn't change it")}");
        if (!ok)
            Alert($"Windows didn't {(show ? "show" : "hide")} the desktop icons.\n\nYou can switch them yourself: right-click the desktop > View > Show desktop icons.");
        return ok;
    }

    void ChangeGroupIcon(SectionVM s)
    {
        var current = _settings.GetGroupStyle(s.SettingsKey);
        DialogOpen?.Invoke(true);
        GroupStyle? picked;
        try
        {
            picked = IconPicker.Ask(Window.GetWindow(this), s.Name,
                current?.Glyph ?? GroupIcons.GlyphFor(s.Name),
                current?.Color ?? (s.TileBrush is SolidColorBrush sb ? Hex(sb.Color) : GroupIcons.ColorFor(s.Name)), current?.Preview == true,
                Theme.Shades?.Skip(1).Take(6).Select(Hex));
        }
        finally { DialogOpen?.Invoke(false); }
        if (picked == null) return;
        _settings.SetGroupStyle(s.SettingsKey, picked);
        SaveSettings();
        StyleGroup(s);
        if (s.UsePreview) EnsureIcons(s.Preview);
    }

    public void NewSection()
    {
        var name = Prompt("New section", "Section name:", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        var safe = Library.SafeFileName(name);
        var dir = Path.Combine(_settings.LibraryPath, safe);
        if (Directory.Exists(dir)) { Alert($"There's already a section called {safe}."); return; }
        try
        {
            Directory.CreateDirectory(dir);
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't create {safe}.\n\n{ex.Message}"); }
    }

    void RenameSection(SectionVM s)
    {
        var name = Prompt("Rename section", "Section name:", s.Name);
        if (string.IsNullOrWhiteSpace(name) || name == s.Name) return;
        var safe = Library.SafeFileName(name);
        var dest = Path.Combine(_settings.LibraryPath, safe);
        try
        {
            if (Directory.Exists(dest) && !string.Equals(dest, s.Path, StringComparison.OrdinalIgnoreCase))
            {
                Alert($"There's already a section called {safe}.");
                return;
            }
            if (string.Equals(dest, s.Path, StringComparison.OrdinalIgnoreCase))
            {
                // Case-only rename: go through a temporary name, which Windows requires.
                var tmp = s.Path + ".renaming";
                Directory.Move(s.Path, tmp);
                Directory.Move(tmp, dest);
            }
            else Directory.Move(s.Path, dest);
            _settings.RenameSection(s.Name, safe);
            SaveSettings();
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't rename {s.Name}.\n\n{ex.Message}"); }
    }

    void DeleteSection(SectionVM s)
    {
        try
        {
            if (Directory.EnumerateFileSystemEntries(s.Path).Any())
            {
                Alert($"{s.Name} still has files in it. Open its folder to check.");
                return;
            }
            Directory.Delete(s.Path);
            _settings.ForgetSection(s.Name);
            SaveSettings();
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't delete {s.Name}.\n\n{ex.Message}"); }
    }

    // ---------- item menu ----------

    void Tile_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is not ItemVM item) return;
        if (item.IsEntry) { EntryMenu(item, sender, e); return; }
        if (DesktopShellItems.IsShellPath(item.Path)) { ShellItemMenu(item, sender, e); return; }
        if (FolderBrowser.FolderOf(item.Path) is string folder) { GroupFolderMenu(item, folder, sender, e); return; }
        // Desktop files can be anything (documents, images…), not only apps and shortcuts.
        bool isApp = Library.IsItemExtension(item.Path);
        bool isLink = item.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
        // In the Desktop group, everything but the library's own loose shortcuts really sits on the desktop.
        bool onDesktop = item.Section.IsDesktop &&
            !string.Equals(Path.GetDirectoryName(item.Path)?.TrimEnd('\\'), _settings.LibraryPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open", () => Launch(item), enabled: !item.IsBroken));
        if (isApp) menu.Items.Add(Item("Run as administrator", () => Launch(item, asAdmin: true), enabled: !item.IsBroken));
        menu.Items.Add(new Separator());

        if (item.Section.IsPinned)
            menu.Items.Add(Item("Remove from shelf (unpin)", () => Unpin(item)));
        else
            menu.Items.Add(Item("Add to shelf (pin)", () => PinPaths(new[] { item.Path }), enabled: !IsPinnedAlready(item.Path)));
        var move = new MenuItem { Header = "Move to" };
        foreach (var s in _sections.Where(s => !s.IsVirtual && s != item.Section))
        {
            var dest = s;
            move.Items.Add(Item(s.Name, () => MoveItem(item, dest)));
        }
        move.Items.Add(new Separator());
        move.Items.Add(Item("New section…", () =>
        {
            var name = Prompt("New section", "Section name:", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            var dir = Path.Combine(_settings.LibraryPath, Library.SafeFileName(name));
            try
            {
                Directory.CreateDirectory(dir);
                var moved = Library.MoveToSection(item.Path, dir);
                _usage.Rename(item.Path, moved);
                Reload();
            }
            catch (Exception ex) { Alert($"Couldn't move {item.Name}.\n\n{ex.Message}"); }
        }));
        menu.Items.Add(move);
        menu.Items.Add(Item("Rename…", () => RenameItem(item)));
        if (isApp) menu.Items.Add(Item("Change icon…", () => ChangeItemIcon(item)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(isApp ? "Show shortcut in Explorer" : "Show in Explorer", () => SelectInExplorer(item.Path)));
        if (isLink)
        {
            var (target, _) = ShellLink.ReadTarget(item.Path);
            menu.Items.Add(Item("Open app's location", () => SelectInExplorer(target), enabled: File.Exists(target) || Directory.Exists(target)));
        }
        menu.Items.Add(Item("Properties", () => ShowProperties(item.Path)));
        menu.Items.Add(new Separator());
        // From the desktop, "remove" deletes the real file (to the Recycle Bin), so say so.
        menu.Items.Add(Item(onDesktop ? "Delete from desktop" : "Remove from shelf", () => RemoveItem(item)));
        if (item.Section.IsDesktop && DesktopIconsItem() is { } icons) { menu.Items.Add(new Separator()); menu.Items.Add(icons); }
        Open(menu, sender, e);
    }

    void MoveItem(ItemVM item, SectionVM dest)
    {
        try
        {
            var moved = Library.MoveToSection(item.Path, dest.Path);
            _usage.Rename(item.Path, moved);
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't move {item.Name}.\n\n{ex.Message}"); }
    }

    void RenameItem(ItemVM item)
    {
        var name = Prompt("Rename", "Name:", item.Name);
        if (string.IsNullOrWhiteSpace(name) || name == item.Name) return;
        try
        {
            var dir = Path.GetDirectoryName(item.Path)!;
            bool isFolder = Directory.Exists(item.Path);
            // Shortcuts are named without their extension ("Notes"); other files show it ("notes.txt").
            bool nameHasExtension = isFolder || item.Name.Equals(item.FileName, StringComparison.OrdinalIgnoreCase);
            var dest = Library.UniquePath(dir, Library.SafeFileName(name) + (nameHasExtension ? "" : Path.GetExtension(item.Path)));
            if (isFolder) Directory.Move(item.Path, dest);
            else File.Move(item.Path, dest);
            _usage.Rename(item.Path, dest);
            var order = _settings.GetItemOrder(item.Section.SettingsKey);
            int i = order.FindIndex(n => n.Equals(item.FileName, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) order[i] = Path.GetFileName(dest);
            _settings.RenameAppIcon(item.FileName, Path.GetFileName(dest));
            SaveSettings();
            IconSources.Configure(_settings);
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't rename {item.Name}.\n\n{ex.Message}"); }
    }

    void ChangeItemIcon(ItemVM item)
    {
        DialogOpen?.Invoke(true);
        try
        {
            var picked = AppIconPicker.Ask(Window.GetWindow(this), item.Name, item.Path, _settings.GetAppIcon(item.FileName));
            if (picked == null) return;
            _settings.SetAppIcon(item.FileName, picked.Spec);
            SaveSettings();
            RefreshIcons();
        }
        finally { DialogOpen?.Invoke(false); }
    }

    /// <summary>Re-reads chosen icons and icon packs and reloads every icon (after either changes).</summary>
    public void RefreshIcons()
    {
        IconSources.Configure(_settings);
        Reload();
    }

    static void Recycle(string path) =>
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

    void RemoveItem(ItemVM item)
    {
        try
        {
            // Only the shortcut goes, and it goes to the Recycle Bin. The app itself is untouched.
            Recycle(item.Path);
            Reload();
        }
        catch (Exception ex) { Alert($"Couldn't remove {item.Name}.\n\n{ex.Message}"); }
    }

    /// <summary>Sends every shortcut whose app is missing to the Recycle Bin, after confirming.</summary>
    public void RemoveMissing()
    {
        var broken = _sections.Where(s => !s.IsVirtual).SelectMany(s => s.Items).Where(i => i.IsBroken).ToList();
        if (broken.Count == 0) return;
        var list = string.Join("\n", broken.Take(15).Select(b => "  " + b.Name)) + (broken.Count > 15 ? $"\n  …and {broken.Count - 15} more" : "");
        DialogOpen?.Invoke(true);
        try
        {
            if (MessageBox.Show(Window.GetWindow(this)!,
                    $"These {broken.Count} shortcuts point to apps that are gone:\n\n{list}\n\nMove the shortcuts to the Recycle Bin?",
                    "LaunchToaster", MessageBoxButton.OKCancel) != MessageBoxResult.OK)
                return;
        }
        finally { DialogOpen?.Invoke(false); }
        foreach (var b in broken)
            try { Recycle(b.Path); } catch { }
        Reload();
    }

    // ---------- header buttons ----------

    void ModeButton_Click(object sender, RoutedEventArgs e) => ToggleModeRequested?.Invoke();

    void ImportButton_Click(object sender, RoutedEventArgs e) => ImportRequested?.Invoke();

    void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        MenuRequested?.Invoke(menu);
        Fonts(menu);
        menu.PlacementTarget = sender as UIElement ?? MenuButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // ---------- helpers ----------

    public static MenuItem Item(string header, Action action, bool enabled = true, bool? check = null)
    {
        var mi = new MenuItem { Header = header, IsEnabled = enabled };
        if (check.HasValue) { mi.IsCheckable = true; mi.IsChecked = check.Value; }
        mi.Click += (_, _) => action();
        return mi;
    }

    /// <summary>Opens at the mouse, or under the element when invoked from the keyboard (Shift+F10 / Menu key).</summary>
    void Open(ContextMenu menu, object target, ContextMenuEventArgs e)
    {
        Fonts(menu);
        menu.PlacementTarget = target as UIElement;
        menu.Placement = e.CursorLeft < 0 ? PlacementMode.Bottom : PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    /// <summary>
    /// Menus inherit fonts from the element they open on; the icon buttons use the symbol font,
    /// which turns menu text into boxes. Pin the text font explicitly.
    /// </summary>
    void Fonts(ContextMenu menu)
    {
        menu.FontFamily = FontFamily;
        menu.FontSize = 13;
    }

    public static void OpenInExplorer(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    static void SelectInExplorer(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    static void ShowProperties(string path)
    {
        try { Native.SHObjectProperties(IntPtr.Zero, 2 /* SHOP_FILEPATH */, path, null); } catch { }
    }

    string? Prompt(string title, string label, string value)
    {
        DialogOpen?.Invoke(true);
        try { return InputDialog.Ask(Window.GetWindow(this), title, label, value); }
        finally { DialogOpen?.Invoke(false); }
    }

    void Alert(string message)
    {
        Diagnostics.Log("Message: " + message.Replace("\n", " "));
        DialogOpen?.Invoke(true);
        try
        {
            var owner = Window.GetWindow(this);
            if (owner != null && owner.IsVisible) MessageBox.Show(owner, message, "LaunchToaster");
            else MessageBox.Show(message, "LaunchToaster");
        }
        finally { DialogOpen?.Invoke(false); }
    }
}
