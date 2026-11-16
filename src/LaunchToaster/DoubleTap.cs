using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace LaunchToaster;

/// <summary>
/// Detects a quick double tap of Ctrl (press-release-press-release, nothing else in between)
/// with a low-level keyboard hook. The hook only watches; every key is passed on unchanged.
/// </summary>
sealed class DoubleTap : IDisposable
{
    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    const uint LLKHF_INJECTED = 0x10;
    const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;

    /// <summary>A tap is a press shorter than this.</summary>
    static readonly TimeSpan MaxTapHold = TimeSpan.FromMilliseconds(300);

    /// <summary>The second tap must start within this of the first one ending.</summary>
    static readonly TimeSpan MaxGap = TimeSpan.FromMilliseconds(400);

    readonly HookProc _proc;   // kept alive: the OS calls it
    readonly Dispatcher _dispatcher;
    readonly Action _onDoubleTap;
    IntPtr _hook;
    bool _ctrlDown, _interrupted;
    long _downAt, _lastTapEnd;
    int _taps;

    public DoubleTap(Action onDoubleTap)
    {
        _onDoubleTap = onDoubleTap;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _proc = Hook;
        using var module = Process.GetCurrentProcess().MainModule!;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module.ModuleName), 0);
    }

    public bool IsActive => _hook != IntPtr.Zero;

    IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if ((info.flags & LLKHF_INJECTED) == 0) Observe(wParam.ToInt32(), info.vkCode);
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    void Observe(int msg, int vk)
    {
        bool isCtrl = vk is VK_CONTROL or VK_LCONTROL or VK_RCONTROL;
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = msg is WM_KEYUP or WM_SYSKEYUP;
        long now = Stopwatch.GetTimestamp();

        if (!isCtrl)
        {
            // Any other key (Ctrl+C, typing…) cancels the sequence.
            if (down) { _interrupted = true; _taps = 0; }
            return;
        }
        if (down)
        {
            if (_ctrlDown) return;   // auto-repeat
            _ctrlDown = true;
            _interrupted = false;
            _downAt = now;
            if (_taps == 1 && Stopwatch.GetElapsedTime(_lastTapEnd, now) > MaxGap) _taps = 0;
        }
        else if (up && _ctrlDown)
        {
            _ctrlDown = false;
            if (_interrupted || Stopwatch.GetElapsedTime(_downAt, now) > MaxTapHold) { _taps = 0; return; }
            if (++_taps == 2)
            {
                _taps = 0;
                // Never do work inside the hook: Windows drops slow hooks.
                _dispatcher.BeginInvoke(_onDoubleTap);
            }
            else _lastTapEnd = now;
        }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT { public int vkCode, scanCode; public uint flags, time; public IntPtr extra; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
}
