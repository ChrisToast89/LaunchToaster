using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LaunchToaster.Core;
using static LaunchToaster.Native;

namespace LaunchToaster;

/// <summary>
/// The small tab on the screen edge in summoned mode. Rest the cursor on it to peek at the shelf,
/// click it to open the shelf, drag it to move it along the edge.
/// </summary>
sealed class EdgeHandle : Window
{
    const double BarWidth = 6;     // what you see
    const double HitWidth = 12;    // what you can hover/click (the rest is transparent)
    const double BarHeight = 84;
    const long WS_EX_NOACTIVATE = 0x08000000;

    readonly Border _bar;
    readonly DispatcherTimer _hover;
    IntPtr _hwnd;
    Monitor? _monitor;
    DockEdge _edge;
    double _offset;
    bool _pressed, _dragging;
    POINT _downAt;

    /// <summary>The cursor rested on the handle long enough.</summary>
    public event Action? Peek;

    /// <summary>The handle was clicked.</summary>
    public event Action? OpenRequested;

    /// <summary>The handle was dragged to a new position (0 = top, 1 = bottom).</summary>
    public event Action<double>? Moved;

    public EdgeHandle()
    {
        Style = new Style(typeof(Window));   // keep the Fluent window chrome off
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));   // near-invisible but still hit-testable
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = HitWidth;
        Height = BarHeight;
        Title = "LaunchToaster handle";
        ToolTip = "LaunchToaster: hover to peek, click to open, drag to move";
        ToolTipService.SetInitialShowDelay(this, 1500);
        System.Windows.Automation.AutomationProperties.SetName(this, "LaunchToaster handle");

        _bar = new Border { Width = BarWidth };
        _bar.SetResourceReference(Border.BackgroundProperty, "HandleBg");
        Content = _bar;

        _hover = new DispatcherTimer();
        _hover.Tick += (_, _) => { _hover.Stop(); if (!_pressed) Peek?.Invoke(); };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            long ex = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
        };
        MouseEnter += (_, _) => { _bar.SetResourceReference(Border.BackgroundProperty, "Accent"); _hover.Start(); };
        MouseLeave += (_, _) => { if (!_pressed) _bar.SetResourceReference(Border.BackgroundProperty, "HandleBg"); _hover.Stop(); };
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
    }

    bool _closed;

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    public void ShowAt(Monitor monitor, DockEdge edge, double offset, int hoverMs)
    {
        _monitor = monitor;
        _edge = edge;
        _offset = offset;
        // Windows closes every window when the app shuts down (sign-out included); never reopen then.
        if (_closed) return;
        _hover.Interval = TimeSpan.FromMilliseconds(Math.Max(50, hoverMs));
        _bar.HorizontalAlignment = edge == DockEdge.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _bar.CornerRadius = edge == DockEdge.Left ? new CornerRadius(0, 3, 3, 0) : new CornerRadius(3, 0, 0, 3);
        new WindowInteropHelper(this).EnsureHandle();
        Place();
        if (!IsVisible) Show();
        Place();
    }

    void Place()
    {
        if (_monitor == null) return;
        var m = _monitor;
        int w = (int)Math.Round(HitWidth * m.Scale), h = (int)Math.Round(BarHeight * m.Scale);
        int x = _edge == DockEdge.Left ? m.Bounds.Left : m.Bounds.Right - w;
        int y = m.Work.Top + (int)Math.Round(_offset * Math.Max(0, m.Work.Height - h));
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE);
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = true;
        _dragging = false;
        _hover.Stop();
        GetCursorPos(out _downAt);
        CaptureMouse();
        e.Handled = true;
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || _monitor == null || !GetCursorPos(out var p)) return;
        if (!_dragging && Math.Abs(p.Y - _downAt.Y) < 6 * _monitor.Scale) return;
        _dragging = true;
        int h = (int)Math.Round(BarHeight * _monitor.Scale);
        double range = Math.Max(1, _monitor.Work.Height - h);
        _offset = Math.Clamp((p.Y - h / 2.0 - _monitor.Work.Top) / range, 0, 1);
        Place();
    }

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();
        _bar.SetResourceReference(Border.BackgroundProperty, IsMouseOver ? "Accent" : "HandleBg");
        if (_dragging) Moved?.Invoke(_offset);
        else OpenRequested?.Invoke();
        _dragging = false;
        e.Handled = true;
    }
}
