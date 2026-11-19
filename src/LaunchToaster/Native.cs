using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace LaunchToaster;

static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int WM_ACTIVATE = 0x0006;
    public const int WM_WINDOWPOSCHANGED = 0x0047;
    public const int WM_DISPLAYCHANGE = 0x007E;
    public const int WM_SETTINGCHANGE = 0x001A;

    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOOLWINDOW = 0x00000080;
    public const long WS_EX_APPWINDOW = 0x00040000;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public static readonly IntPtr HWND_BOTTOM = new(1);
    public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool Contains(POINT p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    public const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_ACTIVATE = 6, ABM_WINDOWPOSCHANGED = 9;
    public const uint ABE_LEFT = 0, ABE_RIGHT = 2;
    public const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

    [DllImport("shell32.dll")] public static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string lpString);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    /// <summary>Empties the Recycle Bin; with no flags Windows asks first and shows its own progress.</summary>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool SHObjectProperties(IntPtr hwnd, uint type, string name, string? page);
    [DllImport("kernel32.dll")] public static extern bool AttachConsole(int pid);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    public sealed record Monitor(IntPtr Handle, string Device, RECT Bounds, RECT Work, bool Primary, double Scale);

    /// <summary>The work area (screen minus taskbar and docked bars) of the monitor under a point, in physical pixels.</summary>
    public static RECT? WorkAreaAt(int x, int y)
    {
        var h = MonitorFromPoint(new POINT { X = x, Y = y }, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        return h != IntPtr.Zero && GetMonitorInfo(h, ref info) ? info.rcWork : null;
    }

    public static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref info))
            {
                double scale = GetDpiForMonitor(h, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1.0;
                list.Add(new Monitor(h, info.szDevice, info.rcMonitor, info.rcWork, (info.dwFlags & 1) != 0, scale));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>The monitor named in settings, or the primary one if it's missing or unplugged.</summary>
    public static Monitor FindMonitor(string? device)
    {
        var all = Monitors();
        foreach (var m in all)
            if (device != null && string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase))
                return m;
        foreach (var m in all)
            if (m.Primary) return m;
        return all[0];
    }

    public static void MakeToolWindow(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
    }

    // ---------- desktop icons ----------

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);

    /// <summary>
    /// The window that shows the desktop icons (SHELLDLL_DefView). It sits under Progman, or under
    /// a WorkerW once a wallpaper slideshow or animated wallpaper has started.
    /// </summary>
    static IntPtr DesktopView()
    {
        var view = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        if (view != IntPtr.Zero) return view;
        EnumWindows((w, _) =>
        {
            var cls = new System.Text.StringBuilder(32);
            GetClassName(w, cls, cls.Capacity);
            if (cls.ToString() == "WorkerW")
                view = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
            return view == IntPtr.Zero;
        }, IntPtr.Zero);
        return view;
    }

    /// <summary>Whether Windows is showing desktop icons; null when the desktop can't be found (Explorer not running).</summary>
    public static bool? DesktopIconsVisible()
    {
        var view = DesktopView();
        if (view == IntPtr.Zero) return null;
        var list = FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        return list != IntPtr.Zero && IsWindowVisible(list);
    }

    /// <summary>
    /// Flips Windows' own "Show desktop icons" setting, exactly as the desktop's right-click menu
    /// (View > Show desktop icons) does, so it sticks and can be undone from either place. False if
    /// the desktop can't be found or Explorer doesn't answer within 3 seconds (it's never waited on longer).
    /// </summary>
    public static bool ToggleDesktopIcons()
    {
        const int WM_COMMAND = 0x0111, ToggleDesktopIconsCommand = 0x7402;
        const uint SMTO_ABORTIFHUNG = 0x2;
        var view = DesktopView();
        if (view == IntPtr.Zero) return false;
        return SendMessageTimeout(view, WM_COMMAND, new IntPtr(ToggleDesktopIconsCommand), IntPtr.Zero, SMTO_ABORTIFHUNG, 3000, out _) != IntPtr.Zero;
    }

    /// <summary>GDI or USER objects a process holds (flags 0 = GDI, 1 = USER); for diagnostics.</summary>
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);

    /// <summary>True when the foreground window covers its whole monitor (a game or video).</summary>
    public static bool ForegroundIsFullscreen()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == GetDesktopWindow()) return false;
        var cls = new System.Text.StringBuilder(64);
        GetClassName(fg, cls, cls.Capacity);
        if (cls.ToString() is "WorkerW" or "Progman") return false;
        if (!GetWindowRect(fg, out var r)) return false;
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(MonitorFromWindow(fg, 2), ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }
}
