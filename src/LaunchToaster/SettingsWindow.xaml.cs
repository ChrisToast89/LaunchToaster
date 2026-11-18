using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LaunchToaster.Core;

namespace LaunchToaster;

/// <summary>Every setting in one place. Changes apply immediately; there's no OK/Apply step.</summary>
public partial class SettingsWindow : Window
{
    readonly MainWindow _host;
    readonly ShelfSettings S;
    readonly DispatcherTimer _placementTimer;
    bool _loading = true;

    public SettingsWindow(MainWindow host, ShelfSettings settings)
    {
        _host = host;
        Activated += (_, _) => { if (IsLoaded) ShowDesktopIconsState(); };
        S = settings;
        InitializeComponent();
        _placementTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _placementTimer.Tick += (_, _) => { _placementTimer.Stop(); _host.ApplyPlacement(); };
        Load();
        _loading = false;
    }

    void Load()
    {
        VersionText.Text = $"LaunchToaster {AppInfo.Version}";
        ColumnRadio.IsChecked = S.Layout == ShelfLayout.Column;
        PanelRadio.IsChecked = S.Layout == ShelfLayout.Panel;
        DockedRadio.IsChecked = S.Mode == DockMode.Docked;
        SummonedRadio.IsChecked = S.Mode == DockMode.Summoned;
        EdgeCombo.SelectedIndex = S.Edge == DockEdge.Left ? 0 : 1;

        var monitors = Native.Monitors();
        var current = Native.FindMonitor(S.Monitor);
        MonitorCombo.Items.Clear();
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            MonitorCombo.Items.Add(new ComboBoxItem
            {
                Content = $"Display {i + 1}{(m.Primary ? " (main)" : "")}: {m.Bounds.Width}×{m.Bounds.Height}",
                Tag = m.Device,
            });
            if (m.Device == current.Device) MonitorCombo.SelectedIndex = i;
        }
        MonitorCombo.IsEnabled = monitors.Count > 1;

        WidthSlider.Value = S.Width;
        WidthValue.Text = $"{S.Width:0}";
        HotKeyBox.Text = string.IsNullOrEmpty(S.HotKey) ? "None" : S.HotKey;
        ShowHotKeyStatus(_host.HotKeyProblem);
        DoubleTapCheck.IsChecked = S.DoubleTapCtrl;
        HandleCheck.IsChecked = S.ShowHandle;
        DwellSlider.Value = S.HandleHoverMs;
        DwellValue.Text = $"{S.HandleHoverMs} ms";
        HideAfterLaunchCheck.IsChecked = S.HideAfterLaunch;
        HoverGroupsCheck.IsChecked = S.HoverOpenGroups;
        HoverButtonsCheck.IsChecked = S.HoverShowsButtons;
        GroupHoverSlider.Value = S.GroupHoverMs;
        GroupHoverValue.Text = $"{S.GroupHoverMs} ms";
        ThemeCombo.SelectedIndex = (int)S.Theme;
        BackgroundCombo.SelectedIndex = (int)S.Background;
        NamesCheck.IsChecked = S.ShowNames;
        IconSlider.Value = S.IconSize;
        ShelfSlider.Value = S.ShelfIconSize;
        ShelfValue.Text = $"{S.ShelfIconSize:0} px";
        IconValue.Text = $"{S.IconSize:0} px";
        RecentCheck.IsChecked = S.ShowRecent;
        RecentSlider.Value = S.RecentCount;
        RecentValue.Text = S.RecentCount.ToString();
        LibraryBox.Text = S.LibraryPath;
        DesktopGroupCheck.IsChecked = S.ShowDesktopGroup;
        ShowDesktopIconsState();
        MatchPacksCheck.IsChecked = S.MatchIconPacks;
        LoadPacks();
        StartupCheck.IsChecked = MainWindow.StartsWithWindows();
        UpdateMissing();
        UpdateEnabled();
    }

    void Layout_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        S.Layout = ColumnRadio.IsChecked == true ? ShelfLayout.Column : ShelfLayout.Panel;
        UpdateEnabled();
        Save();
        _host.ApplyLayout();
    }

    void UpdateEnabled()
    {
        WidthSlider.IsEnabled = S.Layout == ShelfLayout.Panel;
        DwellSlider.IsEnabled = S.ShowHandle;
        HoverGroupsCheck.IsEnabled = S.Layout == ShelfLayout.Column;
        HoverButtonsCheck.IsEnabled = S.Layout == ShelfLayout.Column;
        GroupHoverSlider.IsEnabled = S.Layout == ShelfLayout.Column && S.HoverOpenGroups;
        RecentSlider.IsEnabled = S.ShowRecent;
    }

    public void UpdateMissing()
    {
        int n = _host.Panel.MissingCount;
        MissingButton.Content = n == 0 ? "No missing shortcuts" : $"Remove {n} missing shortcut{(n == 1 ? "" : "s")}…";
        MissingButton.IsEnabled = n > 0;
    }

    void Save() => _host.Panel.SaveSettings();

    void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.SetMode(DockedRadio.IsChecked == true ? DockMode.Docked : DockMode.Summoned);
    }

    void Edge_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _host.SetEdge(EdgeCombo.SelectedIndex == 1 ? DockEdge.Right : DockEdge.Left);
    }

    void Monitor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || MonitorCombo.SelectedItem is not ComboBoxItem { Tag: string device }) return;
        _host.SetMonitor(device);
    }

    void Width_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidthValue != null) WidthValue.Text = $"{e.NewValue:0}";
        if (_loading) return;
        S.Width = e.NewValue;
        _placementTimer.Stop();
        _placementTimer.Start();
    }

    void HotKey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab) { e.Handled = false; return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;
        if (key is Key.Escape or Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            SetHotKey("");
            return;
        }
        var parts = new System.Collections.Generic.List<string>();
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0)
        {
            ShowHotKeyStatus("Add Ctrl, Alt, Shift or Win to the key.");
            return;
        }
        parts.Add(KeyName(key));
        SetHotKey(string.Join("+", parts));
    }

    static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        _ => key.ToString(),
    };

    void SetHotKey(string text)
    {
        S.HotKey = text;
        HotKeyBox.Text = text.Length == 0 ? "None" : text;
        Save();
        ShowHotKeyStatus(_host.ApplyHotKey());
    }

    void ShowHotKeyStatus(string? problem)
    {
        HotKeyHint.Text = problem ?? (string.IsNullOrEmpty(S.HotKey)
            ? "Optional. Click the box and press a key combination to add one."
            : "Click the box and press a new combination to change it. Esc clears it.");
        if (problem != null) HotKeyHint.Foreground = System.Windows.Media.Brushes.IndianRed;
        else HotKeyHint.ClearValue(TextBlock.ForegroundProperty);
    }

    void HotKeyClear_Click(object sender, RoutedEventArgs e) => SetHotKey("");

    void DoubleTap_Click(object sender, RoutedEventArgs e)
    {
        S.DoubleTapCtrl = DoubleTapCheck.IsChecked == true;
        Save();
        _host.ApplyDoubleTap();
        ShowHotKeyStatus(_host.HotKeyProblem);
    }

    void Handle_Click(object sender, RoutedEventArgs e)
    {
        S.ShowHandle = HandleCheck.IsChecked == true;
        UpdateEnabled();
        _host.ApplyPlacement();
    }

    void Dwell_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DwellValue != null) DwellValue.Text = $"{e.NewValue:0} ms";
        if (_loading) return;
        S.HandleHoverMs = (int)e.NewValue;
        Save();
        _placementTimer.Stop();
        _placementTimer.Start();
    }

    void HoverGroups_Click(object sender, RoutedEventArgs e)
    {
        S.HoverOpenGroups = HoverGroupsCheck.IsChecked == true;
        UpdateEnabled();
        Save();
    }

    void HoverButtons_Click(object sender, RoutedEventArgs e)
    {
        S.HoverShowsButtons = HoverButtonsCheck.IsChecked == true;
        Save();
        _host.Panel.UpdateChrome();
    }

    void GroupHover_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (GroupHoverValue != null) GroupHoverValue.Text = $"{e.NewValue:0} ms";
        if (_loading) return;
        S.GroupHoverMs = (int)e.NewValue;
        Save();
    }

    void HideAfterLaunch_Click(object sender, RoutedEventArgs e)
    {
        S.HideAfterLaunch = HideAfterLaunchCheck.IsChecked == true;
        Save();
    }

    void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.Theme = (ThemeChoice)Math.Max(0, ThemeCombo.SelectedIndex);
        Save();
        Theme.Apply(S.Theme);
    }

    void Background_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.Background = (PanelBackground)Math.Max(0, BackgroundCombo.SelectedIndex);
        Save();
        Theme.Background = S.Background;
        Theme.Apply(S.Theme);
    }

    void Names_Click(object sender, RoutedEventArgs e)
    {
        S.ShowNames = NamesCheck.IsChecked == true;
        Save();
        _host.Panel.Reload();
    }

    void Shelf_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ShelfValue != null) ShelfValue.Text = $"{e.NewValue:0} px";
        if (_loading) return;
        _host.Panel.SetShelfSize(e.NewValue);
    }

    void Icon_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (IconValue != null) IconValue.Text = $"{e.NewValue:0} px";
        if (_loading) return;
        _host.Panel.SetGlobalSize(e.NewValue);
    }

    void DesktopGroup_Click(object sender, RoutedEventArgs e)
    {
        S.ShowDesktopGroup = DesktopGroupCheck.IsChecked == true;
        Save();
        _host.ApplyLibrary();   // re-watches the desktop and reloads
    }

    /// <summary>Mirrors Windows' current desktop-icons setting (it can also change from the desktop's own menu).</summary>
    void ShowDesktopIconsState()
    {
        var visible = DesktopIcons.Visible();
        HideDesktopIconsCheck.IsEnabled = visible != null;
        HideDesktopIconsCheck.IsChecked = visible == false;
    }

    void HideDesktopIcons_Click(object sender, RoutedEventArgs e)
    {
        _host.Panel.SetDesktopIcons(show: HideDesktopIconsCheck.IsChecked != true);
        ShowDesktopIconsState();
    }

    void Recent_Click(object sender, RoutedEventArgs e)
    {
        S.ShowRecent = RecentCheck.IsChecked == true;
        UpdateEnabled();
        Save();
        _host.Panel.Reload();
    }

    void RecentCount_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RecentValue != null) RecentValue.Text = $"{e.NewValue:0}";
        if (_loading) return;
        S.RecentCount = (int)e.NewValue;
        Save();
        _host.Panel.Reload();
    }

    void LibraryChange_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose the folder that holds your shelf's sections",
            InitialDirectory = System.IO.Directory.Exists(S.LibraryPath) ? S.LibraryPath : null,
        };
        if (dlg.ShowDialog(this) != true) return;
        S.LibraryPath = dlg.FolderName;
        LibraryBox.Text = S.LibraryPath;
        Save();
        _host.ApplyLibrary();
        UpdateMissing();
    }

    void LibraryOpen_Click(object sender, RoutedEventArgs e) => ShelfPanel.OpenInExplorer(S.LibraryPath);

    void Import_Click(object sender, RoutedEventArgs e) => _host.ShowImport(this);

    void Missing_Click(object sender, RoutedEventArgs e)
    {
        _host.Panel.RemoveMissing();
        UpdateMissing();
    }

    void Startup_Click(object sender, RoutedEventArgs e) => MainWindow.SetStartWithWindows(StartupCheck.IsChecked == true);

    // ---------- icon packs ----------

    void LoadPacks(string? select = null)
    {
        PacksList.Items.Clear();
        foreach (var folder in S.IconPacks)
        {
            var pack = IconSources.Packs.FirstOrDefault(p => string.Equals(p.Folder, folder, StringComparison.OrdinalIgnoreCase));
            var detail = !System.IO.Directory.Exists(folder) ? "folder not found"
                : pack != null ? $"{pack.Files.Count} icon file{(pack.Files.Count == 1 ? "" : "s")}" : "";
            var label = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(folder));
            var item = new ListBoxItem { Content = $"{label}  ({detail})", Tag = folder, ToolTip = folder };
            PacksList.Items.Add(item);
            if (string.Equals(folder, select, StringComparison.OrdinalIgnoreCase)) PacksList.SelectedItem = item;
        }
        UpdatePackButtons();
    }

    void UpdatePackButtons()
    {
        PackRemoveButton.IsEnabled = PacksList.SelectedIndex >= 0;
        PackUpButton.IsEnabled = PacksList.SelectedIndex > 0;
    }

    void Packs_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePackButtons();

    /// <summary>Saves the pack list, re-reads the packs and reloads every icon on the shelf.</summary>
    void PacksChanged(string? select = null)
    {
        Save();
        _host.Panel.RefreshIcons();
        LoadPacks(select);
    }

    void AddPack(string folder)
    {
        if (!S.IconPacks.Contains(folder, StringComparer.OrdinalIgnoreCase)) S.IconPacks.Add(folder);
        PacksChanged(folder);
    }

    void MatchPacks_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        S.MatchIconPacks = MatchPacksCheck.IsChecked == true;
        PacksChanged();
    }

    void PackAdd_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder of icons" };
        if (dlg.ShowDialog(this) == true) AddPack(dlg.FolderName);
    }

    void PackImport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import an icon package",
            Filter = "Icon packages (*.ip, *.zip)|*.ip;*.zip|All files|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        var name = System.IO.Path.GetFileName(dlg.FileName);
        try
        {
            var folder = IconPack.Import(dlg.FileName, IconPack.PacksRoot);
            if (IconPack.Load(folder).Files.Count == 0)
                MessageBox.Show(this, $"{name} was unpacked, but it has no .ico, .png or .icl icons in it.", "LaunchToaster");
            AddPack(folder);
        }
        catch (System.IO.InvalidDataException)
        {
            MessageBox.Show(this,
                $"{name} isn't a zip-based package.\n\nNewer IconPackager themes (.iconpackage) use Stardock's own format. In IconPackager, right-click the package and choose \"Zip package\" to save it as a .ip file, then import that.",
                "LaunchToaster");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't import {name}.\n\n{ex.Message}", "LaunchToaster");
        }
    }

    void PackUp_Click(object sender, RoutedEventArgs e)
    {
        int i = PacksList.SelectedIndex;
        if (i <= 0 || i >= S.IconPacks.Count) return;
        (S.IconPacks[i - 1], S.IconPacks[i]) = (S.IconPacks[i], S.IconPacks[i - 1]);
        PacksChanged(S.IconPacks[i - 1]);
    }

    void PackRemove_Click(object sender, RoutedEventArgs e)
    {
        if (PacksList.SelectedItem is not ListBoxItem { Tag: string folder }) return;
        S.IconPacks.RemoveAll(p => string.Equals(p, folder, StringComparison.OrdinalIgnoreCase));
        PacksChanged();
    }

    void DataFolder_Click(object sender, RoutedEventArgs e) => ShelfPanel.OpenInExplorer(ShelfSettings.ConfigDir);

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
