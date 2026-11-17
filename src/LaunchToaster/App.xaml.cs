using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using LaunchToaster.Core;
using Microsoft.Win32;

namespace LaunchToaster;

public partial class App : Application
{
    const string MutexName = @"Local\LaunchToaster.Instance";
    const string ShowEventName = @"Local\LaunchToaster.Show";
    const string ExitEventName = @"Local\LaunchToaster.Exit";

    Mutex? _mutex;
    EventWaitHandle? _showEvent;
    EventWaitHandle? _exitEvent;
    MainWindow? _main;
    Tray? _tray;
    ShelfSettings? _settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--render"))
        {
            try { RenderMode.Run(e.Args); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "launchtoaster-render-error.txt"), ex.ToString()); }
            Shutdown();
            return;
        }

        if (e.Args.Contains("--exit"))
        {
            RequestRunningInstanceExit();
            Shutdown();
            return;
        }

        bool quiet = e.Args.Contains("--quiet");
        int installAt = Array.IndexOf(e.Args, "--install");
        if (installAt >= 0)
        {
            var folder = installAt + 1 < e.Args.Length && !e.Args[installAt + 1].StartsWith("--") ? e.Args[installAt + 1] : null;
            Shutdown(Installer.Install(folder, quiet));
            return;
        }
        if (e.Args.Contains("--uninstall"))
        {
            Shutdown(Installer.Uninstall(quiet));
            return;
        }

        // "Restart" from the tray: wait for the old copy to finish exiting before taking over.
        int afterAt = Array.IndexOf(e.Args, "--after");
        if (afterAt >= 0 && afterAt + 1 < e.Args.Length && int.TryParse(e.Args[afterAt + 1], out var oldPid))
        {
            try { using var old = System.Diagnostics.Process.GetProcessById(oldPid); old.WaitForExit(20_000); }
            catch (ArgumentException) { /* already gone */ }
        }

        // Carry settings and the library over from the app's previous name, once.
        Migration.FromOldName();

        // One shelf at a time: a second launch just shows the running one.
        _mutex = new Mutex(true, MutexName, out bool first);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        if (!first)
        {
            _showEvent.Set();
            Shutdown();
            return;
        }

        // Windows sign-out, or an installer's Restart Manager asking us to close.
        SessionEnding += (_, _) => _main?.ExitApp();

        DispatcherUnhandledException += (_, ex) =>
        {
            LogError(ex.Exception);
            Diagnostics.Log($"Error (recovered): {ex.Exception.GetType().Name}: {ex.Exception.Message}");
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            LogError(ex.ExceptionObject as Exception);
            _main?.Cleanup();
        };

        _settings = ShelfSettings.Load();
        Theme.Background = _settings.Background;
        Theme.Apply(_settings.Theme);
        SystemEvents.UserPreferenceChanged += (_, a) =>
        {
            // Windows light/dark or accent color changed.
            if (a.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
                Dispatcher.BeginInvoke(() => Theme.Apply(_settings.Theme));
        };

        bool firstRun = !_settings.FirstRunDone;
        _settings.FirstRunDone = true;
        try { _settings.Save(); } catch { }

        _main = new MainWindow(_settings, new UsageStore());
        _main.Start();
        _tray = new Tray(_main, _settings);
        Diagnostics.Start(Dispatcher);

        if (firstRun && _main.Panel.IsLibraryEmpty)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => _main.ShowImport(null, welcome: true));

        var showEvent = _showEvent;
        var exitEvent = _exitEvent;
        var listener = new Thread(() =>
        {
            while (true)
            {
                int which = WaitHandle.WaitAny(new WaitHandle[] { showEvent, exitEvent });
                if (which == 0) Dispatcher.BeginInvoke(() => _main?.ShowPanel());
                else { Dispatcher.BeginInvoke(() => _main?.ExitApp()); return; }
            }
        }) { IsBackground = true, Name = "InstanceListener" };
        listener.Start();
    }

    /// <summary>
    /// LaunchToaster.exe --exit: asks the running shelf to quit cleanly and waits (up to 10 s) for it to go.
    /// <paramref name="oldName"/> targets a copy still running under the app's previous name.
    /// </summary>
    public static void RequestRunningInstanceExit(bool oldName = false)
    {
        var exitName = oldName ? @"Local\EdgeShelf.Exit" : ExitEventName;
        var mutexName = oldName ? @"Local\EdgeShelf.Instance" : MutexName;
        if (!EventWaitHandle.TryOpenExisting(exitName, out var exit)) return;
        using (exit) exit.Set();
        try
        {
            using var mutex = new Mutex(false, mutexName);
            if (mutex.WaitOne(TimeSpan.FromSeconds(10))) mutex.ReleaseMutex();
        }
        catch (AbandonedMutexException) { /* the shelf exited; that's what we wanted */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _main?.Cleanup();
        _tray?.Dispose();
        if (_main != null) Diagnostics.Stop($"clean-up took {timer.ElapsedMilliseconds} ms");
        base.OnExit(e);
    }

    static void LogError(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(ShelfSettings.ConfigDir);
            var log = Path.Combine(ShelfSettings.ConfigDir, "error.log");
            if (File.Exists(log) && new FileInfo(log).Length > 1_000_000) File.Move(log, log + ".old", overwrite: true);
            File.AppendAllText(log, $"[{DateTime.Now:u}] LaunchToaster {AppInfo.Version}\n{ex}\n\n");
        }
        catch { }
    }
}
