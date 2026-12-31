using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using LaunchToaster.Core;
using Microsoft.Win32;
using static LaunchToaster.Native;

namespace LaunchToaster;

/// <summary>
/// Hosts the shelf panel and handles where it lives: docked as an app bar, or summoned by
/// hotkey / screen edge and hidden again when you're done.
/// </summary>
public partial class MainWindow : Window
{
    const int HotKeyId = 0xED51;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "LaunchToaster";

    readonly ShelfSettings S;
    readonly DispatcherTimer _handleTimer;
    readonly DispatcherTimer _leaveTimer;
    readonly uint _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
    readonly EdgeHandle _handle = new();
    IntPtr _hwnd;
    AppBar? _appBar;
    DoubleTap? _doubleTap;
    int _dialogDepth;
    bool _summonedByEdge;
    bool _exiting;
    Monitor? _monitor;
    POINT _gripStart;
    double _gripStartWidth;
    SettingsWindow? _settingsWindow;

    public ShelfPanel Panel { get; }

    /// <summary>Why the hotkey isn't active, or null when it is.</summary>
    public string? HotKeyProblem { get; private set; }

    /// <summary>Raised when the tray icon needs re-adding (Explorer restarted).</summary>
    public event Action? ShellRestarted;

    public MainWindow(ShelfSettings settings, UsageStore usage)
    {
        S = settings;
        InitializeComponent();
        Panel = new ShelfPanel(settings, usage);
        PanelHost.Content = Panel;
        Panel.WidthChanged += Place;
        Panel.SizeChanged += (_, _) => UpdatePanelPosition();
        SizeChanged += (_, _) => UpdatePanelPosition();

        Panel.Launched += () => { if (S.Mode == DockMode.Summoned && S.HideAfterLaunch) HidePanel(); };
        Panel.ToggleModeRequested += () => SetMode(S.Mode == DockMode.Docked ? DockMode.Summoned : DockMode.Docked);
        Panel.MenuRequested += FillMenu;
        Panel.ImportRequested += () => ShowImport(null);
        Panel.DialogOpen += open =>
        {
            _dialogDepth = Math.Max(0, _dialogDepth + (open ? 1 : -1));
            Diagnostics.Log(open ? $"Dialog opened (depth {_dialogDepth})." : $"Dialog closed (depth {_dialogDepth}).");
        };

        // After sleep, unlock or a remote session, transparent windows can stop repainting until
        // something moves them; re-place the shelf so it redraws and stays clickable.
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(DispatcherPriority.Background, Refresh); };
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, Refresh);
        };

        Deactivated += (_, _) =>
        {
            if (_dialogDepth > 0) return;
            if (S.Mode == DockMode.Summoned && IsVisible) HidePanel();
            else Panel.CloseFlyout();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (!Panel.HandleEscape() && S.Mode == DockMode.Summoned) HidePanel();
            e.Handled = true;
        };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, Place);
        // Alt+F4 hides rather than destroys; only Exit ends the app.
        Closing += (_, e) =>
        {
            if (_exiting) return;
            e.Cancel = true;
            HidePanel();
        };

        // Keeps the handle out of the way of fullscreen games and videos.
        _handleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _handleTimer.Tick += (_, _) => UpdateHandle();
        _leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _leaveTimer.Tick += (_, _) => LeaveTick();

        _handle.Peek += () => ShowPanel(activate: false, byEdge: true);
        _handle.OpenRequested += () => ShowPanel();
        _handle.Moved += offset => { S.HandleOffset = offset; Save(); UpdatePanelPosition(); };
    }

    /// <summary>Creates the window handle, registers the hotkey and applies the saved mode.</summary>
    public void Start()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        MakeToolWindow(_hwnd);
        HwndSource.FromHwnd(_hwnd).AddHook(WndProc);
        _appBar = new AppBar(_hwnd);
        // An open flyout is a window of its own; don't leave it floating over a fullscreen app.
        _appBar.FullscreenChanged += full => { if (full) Panel.CloseFlyout(); };
        ApplyHotKey();
        ApplyMode();
    }

    /// <summary>Turns double-tap Ctrl on or off to match settings.</summary>
    public void ApplyDoubleTap()
    {
        if (S.DoubleTapCtrl && _doubleTap == null) _doubleTap = new DoubleTap(TogglePanel);
        else if (!S.DoubleTapCtrl && _doubleTap != null) { _doubleTap.Dispose(); _doubleTap = null; }
    }

    /// <summary>Shows the edge handle when the shelf is summoned-and-hidden; hides it otherwise or over fullscreen apps.</summary>
    void UpdateHandle()
    {
        bool want = S.Mode == DockMode.Summoned && S.ShowHandle && !IsVisible && !ForegroundIsFullscreen();
        if (want) _handle.ShowAt(_monitor ?? FindMonitor(S.Monitor), S.Edge, S.HandleOffset, S.HandleHoverMs);
        else if (_handle.IsVisible) _handle.Hide();
    }

    // ---------- mode and placement ----------

    public void SetMode(DockMode mode)
    {
        S.Mode = mode;
        Save();
        ApplyMode();
    }

    public void SetEdge(DockEdge edge)
    {
        if (S.Edge == edge) return;
        _appBar?.Undock();
        S.Edge = edge;
        Save();
        ApplyMode();
    }

    public void SetMonitor(string device)
    {
        _appBar?.Undock();
        S.Monitor = device;
        Save();
        ApplyMode();
    }

    /// <summary>Switches between the Column and Panel layouts.</summary>
    public void ApplyLayout()
    {
        Panel.ApplyLayout();
        ApplyPlacement();
    }

    /// <summary>Re-applies mode, edge, width and edge-trigger settings.</summary>
    public void ApplyPlacement()
    {
        Save();
        ApplyMode();
    }

    void ApplyMode()
    {
        _monitor = FindMonitor(S.Monitor);
        ApplyEdgeVisuals();
        Panel.UpdateModeButton();
        ApplyDoubleTap();
        if (S.Mode == DockMode.Docked)
        {
            _handleTimer.Stop();
            _leaveTimer.Stop();
            UpdateHandle();
            // Claim the strip and move there first, then show, so it doesn't flash at a default spot.
            _appBar!.Dock(DockLayout);
            ShowActivated = false;
            Show();
            _appBar.Dock(DockLayout);
        }
        else
        {
            _appBar!.Undock();
            HidePanel();
            if (S.ShowHandle) _handleTimer.Start(); else _handleTimer.Stop();
        }
    }

    /// <summary>After waking or unlocking: close any flyout, re-place the shelf and repaint it.</summary>
    void Refresh()
    {
        if (_exiting) return;
        Diagnostics.Log("Refreshing the shelf after wake/unlock.");
        Panel.CloseFlyout();
        _monitor = null;
        Place();
        InvalidateVisual();
        Panel.InvalidateVisual();
        UpdateLayout();
    }

    /// <summary>Re-applies position after a monitor, DPI or width change.</summary>
    void Place()
    {
        _monitor = FindMonitor(S.Monitor);
        Panel.FlyoutMaxHeight = Math.Max(200, _monitor.Work.Height / _monitor.Scale - 40);
        if (S.Mode == DockMode.Docked) _appBar?.Dock(DockLayout);
        else if (IsVisible) PositionSummoned();
    }

    void ApplyEdgeVisuals()
    {
        var inner = S.Edge == DockEdge.Left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        EdgeLine.HorizontalAlignment = inner;
        Grip.HorizontalAlignment = inner;
        bool column = S.Layout == ShelfLayout.Column;
        Grip.Visibility = column ? Visibility.Collapsed : Visibility.Visible;
        PanelHost.VerticalAlignment = column ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        if (!column) PanelHost.Margin = new Thickness(0);
        UpdatePanelPosition();
    }

    /// <summary>Column layout: the stack sits at the handle's height (the middle of the edge by default), not at the top.</summary>
    void UpdatePanelPosition()
    {
        if (S.Layout != ShelfLayout.Column) return;
        double free = Math.Max(0, ActualHeight - Panel.ActualHeight);
        double top = Math.Round(free * S.HandleOffset);
        if (Math.Abs(PanelHost.Margin.Top - top) > 0.5) PanelHost.Margin = new Thickness(0, top, 0, 0);
        PanelHost.MaxHeight = Math.Max(0, ActualHeight);
    }

    /// <summary>Column layout is exactly one icon wide; Panel layout uses the width you set.</summary>
    double ShelfWidth => S.Layout == ShelfLayout.Column ? S.ShelfIconSize + 12 : S.Width;

    int WidthPx(Monitor m) => (int)Math.Round(ShelfWidth * m.Scale);

    (uint, RECT) DockLayout()
    {
        // Re-read every time: the shell calls back here when the taskbar or other bars change the work area.
        var m = _monitor = FindMonitor(S.Monitor);
        int w = WidthPx(m);
        // Full monitor width edge, but stop at the taskbar vertically.
        var rect = S.Edge == DockEdge.Left
            ? new RECT(m.Bounds.Left, m.Work.Top, m.Bounds.Left + w, m.Work.Bottom)
            : new RECT(m.Bounds.Right - w, m.Work.Top, m.Bounds.Right, m.Work.Bottom);
        return (S.Edge == DockEdge.Left ? ABE_LEFT : ABE_RIGHT, rect);
    }

    void PositionSummoned()
    {
        var m = _monitor ?? FindMonitor(S.Monitor);
        int w = WidthPx(m);
        int x = S.Edge == DockEdge.Left ? m.Work.Left : m.Work.Right - w;
        SetWindowPos(_hwnd, HWND_TOPMOST, x, m.Work.Top, w, m.Work.Height, SWP_NOACTIVATE);
    }

    public void ShowPanel(bool activate = true, bool byEdge = false)
    {
        if (S.Mode == DockMode.Docked)
        {
            Activate();
            SetForegroundWindow(_hwnd);
            Panel.FocusShelf();
            return;
        }
        _monitor = FindMonitor(S.Monitor);
        PositionSummoned();
        ShowActivated = activate;
        if (_handle.IsVisible) _handle.Hide();
        Show();
        PositionSummoned();
        _summonedByEdge = byEdge;
        if (activate)
        {
            Activate();
            SetForegroundWindow(_hwnd);
            Panel.FocusShelf();
        }
        if (byEdge) _leaveTimer.Start();
    }

    public void HidePanel()
    {
        _leaveTimer.Stop();
        _summonedByEdge = false;
        if (S.Mode != DockMode.Summoned) return;
        Hide();
        Panel.ResetView();
        UpdateHandle();
    }

    public void TogglePanel()
    {
        if (S.Mode == DockMode.Summoned && IsVisible && IsActive) HidePanel();
        else ShowPanel();
    }

    /// <summary>A shelf revealed by the handle (and never clicked) hides when the cursor leaves it.</summary>
    void LeaveTick()
    {
        if (!_summonedByEdge || !IsVisible || IsActive || _dialogDepth > 0) { if (!IsVisible) _leaveTimer.Stop(); return; }
        if (!GetCursorPos(out var p)) return;
        if (Panel.ContainsScreenPoint(p.X, p.Y) || Mouse.Captured != null || OpenPopups() > (Panel.FlyoutOpen ? 1 : 0)) return;
        HidePanel();
    }

    /// <summary>Open popups (menus, tooltips, the flyout).</summary>
    static int OpenPopups() =>
        PresentationSource.CurrentSources.OfType<HwndSource>().Count(s => s.RootVisual?.GetType().Name == "PopupRoot");

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotKeyId)
        {
            TogglePanel();
            handled = true;
        }
        else if (msg == WM_DISPLAYCHANGE)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, Place);
        }
        else if (msg == _taskbarCreatedMsg)
        {
            // Explorer restarted: its app bar list is gone, so register again.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                _appBar?.Forget();
                if (S.Mode == DockMode.Docked) _appBar?.Dock(DockLayout);
                ShellRestarted?.Invoke();
            });
        }
        return IntPtr.Zero;
    }

    // ---------- resize grip ----------

    void Grip_DragStarted(object sender, DragStartedEventArgs e)
    {
        GetCursorPos(out _gripStart);
        _gripStartWidth = S.Width;
    }

    void Grip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!GetCursorPos(out var p)) return;
        var m = _monitor ?? FindMonitor(S.Monitor);
        double dx = (p.X - _gripStart.X) / m.Scale;
        S.Width = Math.Clamp(Math.Round(_gripStartWidth + (S.Edge == DockEdge.Left ? dx : -dx)), ShelfSettings.MinWidth, ShelfSettings.MaxWidth);
        // Resize live without re-docking on every move (that makes other windows jump around).
        GetWindowRect(_hwnd, out var r);
        int w = WidthPx(m);
        int x = S.Edge == DockEdge.Left ? r.Left : r.Right - w;
        SetWindowPos(_hwnd, IntPtr.Zero, x, r.Top, w, r.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void Grip_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        Save();
        Place();
    }

    // ---------- hotkey ----------

    /// <summary>(Re)registers the hotkey from settings. Returns the problem, if any.</summary>
    public string? ApplyHotKey()
    {
        if (_hwnd == IntPtr.Zero) return null;
        UnregisterHotKey(_hwnd, HotKeyId);
        HotKeyProblem = null;
        if (string.IsNullOrWhiteSpace(S.HotKey)) return null;
        if (!HotKey.TryParse(S.HotKey, out var mods, out var vk))
            HotKeyProblem = $"\"{S.HotKey}\" isn't a usable hotkey. Include Ctrl, Alt, Shift or Win.";
        else if (!Native.RegisterHotKey(_hwnd, HotKeyId, mods | HotKey.MOD_NOREPEAT, vk))
            HotKeyProblem = $"{S.HotKey} is already used by another app or by Windows. Pick another.";
        return HotKeyProblem;
    }

    // ---------- library ----------

    public void ApplyLibrary()
    {
        Panel.RestartWatching();
        Panel.Reload();
    }

    public void ShowImport(Window? owner, bool welcome = false)
    {
        var win = new ImportWindow(S, welcome);
        if (owner != null && owner.IsVisible) win.Owner = owner;
        _dialogDepth++;
        try { win.ShowDialog(); }
        finally { _dialogDepth--; }
        if (win.Changed) Panel.Reload();
        _settingsWindow?.UpdateMissing();
    }

    public void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(this, S);
        _dialogDepth++;
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; _dialogDepth--; };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    // ---------- menu ----------

    void FillMenu(ContextMenu menu)
    {
        MenuItem Item(string h, Action a, bool enabled = true, bool? check = null) => ShelfPanel.Item(h, a, enabled, check);

        menu.Items.Add(Item("Docked", () => SetMode(DockMode.Docked), check: S.Mode == DockMode.Docked));
        menu.Items.Add(Item("Summoned", () => SetMode(DockMode.Summoned), check: S.Mode == DockMode.Summoned));
        var edge = new MenuItem { Header = "Screen edge" };
        edge.Items.Add(Item("Left", () => SetEdge(DockEdge.Left), check: S.Edge == DockEdge.Left));
        edge.Items.Add(Item("Right", () => SetEdge(DockEdge.Right), check: S.Edge == DockEdge.Right));
        menu.Items.Add(edge);
        bool startup = StartsWithWindows();
        menu.Items.Add(Item("Start with Windows", () => SetStartWithWindows(!startup), check: startup));
        if (HotKeyProblem != null) menu.Items.Add(Item(HotKeyProblem, () => ShowSettings()));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Add from Start…", () => Panel.AddFromStart()));
        menu.Items.Add(Item("Add app to shelf…", Panel.AddAppToShelf));
        menu.Items.Add(Item("New group…", Panel.NewSection));
        menu.Items.Add(Item("Import apps…", () => ShowImport(null)));
        int missing = Panel.MissingCount;
        if (missing > 0) menu.Items.Add(Item($"Remove {missing} missing shortcut{(missing == 1 ? "" : "s")}…", Panel.RemoveMissing));
        menu.Items.Add(Item("Open library folder", () => ShelfPanel.OpenInExplorer(S.LibraryPath)));
        if (Panel.DesktopIconsItem() is { } icons) menu.Items.Add(icons);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Settings…", ShowSettings));
        menu.Items.Add(Item("Exit", ExitApp));
    }

    void Save() => Panel.SaveSettings();

    /// <summary>Where Windows' Settings > Apps > Startup switch records an entry it turned off.</summary>
    const string StartupApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>On only if the sign-in entry exists and Windows' Startup apps switch hasn't turned it off.</summary>
    public static bool StartsWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(RunValue) is not string) return false;
        using var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedKey);
        // The first byte is even when enabled (02, 06) and odd when turned off (03, 07).
        return approved?.GetValue(RunValue) is not byte[] { Length: > 0 } flags || (flags[0] & 1) == 0;
    }

    public static void SetStartWithWindows(bool on)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
            else if (key.GetValue(RunValue) != null) key.DeleteValue(RunValue);
        }
        // Clear Windows' "turned off" mark too, so switching it on here really turns it on.
        using var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedKey, writable: true);
        if (approved?.GetValue(RunValue) != null) approved.DeleteValue(RunValue);
    }

    /// <summary>Gives the reserved screen strip back. Safe to call more than once.</summary>
    public void Cleanup()
    {
        try { _appBar?.Undock(); } catch { }
        try { UnregisterHotKey(_hwnd, HotKeyId); } catch { }
        try { _doubleTap?.Dispose(); _doubleTap = null; } catch { }
        try { _handle.Close(); } catch { }
    }

    public void ExitApp()
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _exiting = true;
        Save();
        long saved = timer.ElapsedMilliseconds;
        Cleanup();
        Diagnostics.Log($"Exit requested: saving took {saved} ms, giving back the screen strip and hotkeys {timer.ElapsedMilliseconds - saved} ms.");
        _settingsWindow?.Close();
        Application.Current.Shutdown();
    }

    /// <summary>Starts a fresh copy (it waits for this one to finish exiting), then exits.</summary>
    public void RestartApp()
    {
        Diagnostics.Log("Restart requested.");
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, $"--after {Environment.ProcessId}")
            { UseShellExecute = false });
        }
        catch (Exception ex) { Diagnostics.Log($"Restart failed to start a new copy: {ex.Message}"); return; }
        ExitApp();
    }
}
