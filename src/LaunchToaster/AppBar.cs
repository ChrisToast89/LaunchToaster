using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using static LaunchToaster.Native;

namespace LaunchToaster;

/// <summary>
/// Registers a window as a Windows "app bar": the shell reserves a strip of screen for it, the
/// same way it does for the taskbar, so maximized windows stop at its edge.
/// </summary>
sealed class AppBar : IDisposable
{
    readonly IntPtr _hwnd;
    readonly uint _callbackMessage;
    readonly HwndSource _source;
    bool _registered;
    Func<(uint Edge, RECT Rect)>? _layout;

    /// <summary>Raised when a fullscreen app opens (true) or closes (false) on this monitor.</summary>
    public event Action<bool>? FullscreenChanged;

    public bool IsRegistered => _registered;

    public AppBar(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _callbackMessage = RegisterWindowMessage("LaunchToaster.AppBarMessage");
        _source = HwndSource.FromHwnd(hwnd);
        _source.AddHook(Hook);
    }

    /// <param name="layout">Returns the wanted edge and full rectangle (physical pixels). Re-queried whenever the shell asks us to re-dock.</param>
    public void Dock(Func<(uint Edge, RECT Rect)> layout)
    {
        _layout = layout;
        if (!_registered)
        {
            var abd = Data();
            abd.uCallbackMessage = _callbackMessage;
            SHAppBarMessage(ABM_NEW, ref abd);
            _registered = true;
        }
        Reposition();
    }

    void Reposition()
    {
        if (!_registered || _layout == null) return;
        var (edge, want) = _layout();
        int width = want.Width;

        var abd = Data();
        abd.uEdge = edge;
        abd.rc = want;
        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        // The shell may have pushed us inward past another app bar; keep our width from there.
        if (edge == ABE_LEFT) abd.rc.Right = abd.rc.Left + width;
        else abd.rc.Left = abd.rc.Right - width;
        SHAppBarMessage(ABM_SETPOS, ref abd);

        var r = abd.rc;
        SetWindowPos(_hwnd, HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, SWP_NOACTIVATE);
    }

    /// <summary>After Explorer restarts our registration is gone; forget it so Dock registers afresh.</summary>
    public void Forget() => _registered = false;

    public void Undock()
    {
        if (!_registered) return;
        var abd = Data();
        SHAppBarMessage(ABM_REMOVE, ref abd);
        _registered = false;
    }

    APPBARDATA Data() => new() { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd };

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (!_registered) return IntPtr.Zero;
        if (msg == _callbackMessage)
        {
            switch (wParam.ToInt32())
            {
                case ABN_POSCHANGED:
                    Reposition();
                    break;
                case ABN_FULLSCREENAPP:
                    bool full = lParam != IntPtr.Zero;
                    Diagnostics.Log(full ? "A fullscreen app opened on this monitor." : "The fullscreen app closed.");
                    SetWindowPos(_hwnd, full ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    FullscreenChanged?.Invoke(full);
                    break;
            }
            handled = true;
        }
        else if (msg == WM_ACTIVATE)
        {
            var abd = Data();
            SHAppBarMessage(ABM_ACTIVATE, ref abd);
        }
        else if (msg == WM_WINDOWPOSCHANGED)
        {
            var abd = Data();
            SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref abd);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Undock();
        _source.RemoveHook(Hook);
    }
}
