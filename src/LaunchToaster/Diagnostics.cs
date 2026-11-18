using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using LaunchToaster.Core;
using Microsoft.Win32;

namespace LaunchToaster;

/// <summary>
/// A small running log (%APPDATA%\LaunchToaster\diagnostics.log) for problems that only show up
/// after hours: resource use every 15 minutes, sleep/wake, lock/unlock, display changes, dialogs,
/// and any time the shelf's UI thread stops responding. Nothing leaves the PC.
/// </summary>
static class Diagnostics
{
    const long MaxBytes = 1_000_000;
    static readonly object Gate = new();
    static Timer? _snapshots;
    static Thread? _watchdog;
    static volatile bool _stopping;

    public static string LogPath => Path.Combine(ShelfSettings.ConfigDir, "diagnostics.log");

    public static void Log(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(ShelfSettings.ConfigDir);
                var log = LogPath;
                if (File.Exists(log) && new FileInfo(log).Length > MaxBytes) File.Move(log, log + ".old", overwrite: true);
                File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
            }
        }
        catch { /* logging must never take the app down */ }
    }

    /// <summary>Starts the periodic snapshot, the UI watchdog and the system-event notes.</summary>
    public static void Start(Dispatcher ui)
    {
        Log($"Started LaunchToaster {AppInfo.Version} (pid {Environment.ProcessId}, Windows {Environment.OSVersion.Version}). {Snapshot()}");
        _snapshots = new Timer(_ => Log(Snapshot()), null, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15));

        SystemEvents.PowerModeChanged += (_, e) => Log($"Power: {e.Mode}");
        SystemEvents.SessionSwitch += (_, e) => Log($"Session: {e.Reason}");
        SystemEvents.DisplaySettingsChanged += (_, _) => Log("Display settings changed");

        // Watchdog: every 2 s, ask the UI thread to answer. If it takes over 5 s, note it once, then
        // note how long it was stuck when it answers again.
        _watchdog = new Thread(() =>
        {
            while (!_stopping)
            {
                Thread.Sleep(2000);
                if (_stopping) return;
                using var answered = new ManualResetEventSlim(false);
                var sent = Stopwatch.StartNew();
                try { ui.BeginInvoke(DispatcherPriority.Normal, () => answered.Set()); }
                catch { return; }   // dispatcher shut down
                if (answered.Wait(5000)) continue;
                Log($"UI thread not responding for 5 s. {Snapshot()}");
                while (!_stopping && !answered.Wait(5000)) { }
                if (!_stopping) Log($"UI thread responding again after {sent.Elapsed.TotalSeconds:0} s.");
            }
        }) { IsBackground = true, Name = "UiWatchdog" };
        _watchdog.Start();
        RenderWatchdog.Start(ui);
    }

    public static void Stop(string why)
    {
        _stopping = true;
        _snapshots?.Dispose();
        RenderWatchdog.Stop();
        Log($"Exiting ({why}). {Snapshot()}");
    }

    /// <summary>Memory, handles, GDI/USER objects and threads: the numbers that climb when something leaks.</summary>
    public static string Snapshot()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            p.Refresh();
            uint gdi = Native.GetGuiResources(p.Handle, 0), user = Native.GetGuiResources(p.Handle, 1);
            return $"Memory {p.PrivateMemorySize64 / 1048576} MB (working set {p.WorkingSet64 / 1048576} MB), handles {p.HandleCount}, " +
                   $"GDI {gdi}, USER {user}, threads {p.Threads.Count}, icons cached {IconLoader.CachedCount}, render restarts {RenderWatchdog.Restarts}, up {DateTime.Now - p.StartTime:d\\.hh\\:mm}.";
        }
        catch (Exception ex) { return $"(snapshot failed: {ex.Message})"; }
    }
}
