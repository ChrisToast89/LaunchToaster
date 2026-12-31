using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using LaunchToaster.Core;
using Microsoft.Win32;

namespace LaunchToaster;

/// <summary>
/// Self-install without a separate setup program:
///   LaunchToaster.exe --install [folder] [--quiet]   copy this build to the folder (default
///       %LOCALAPPDATA%\Programs\LaunchToaster), add a Start menu entry, and register it with
///       Windows (Settings > Apps lists it, with Uninstall). Re-running it updates in place.
///   LaunchToaster.exe --uninstall [--quiet]          the reverse. Your library and settings are kept.
/// Everything is per-user (HKCU), so no admin rights are needed.
/// </summary>
static class Installer
{
    public const string AppName = "LaunchToaster";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    static string StartMenuShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    static string LogPath => Path.Combine(Path.GetTempPath(), "launchtoaster-install.log");

    /// <returns>Process exit code: 0 = success.</returns>
    public static int Install(string? folder, bool quiet)
    {
        var log = new System.Text.StringBuilder($"[{DateTime.Now:u}] Install {AppInfo.Version}\n");
        try
        {
            // A path with a quote in it means the command line was mangled (often "C:\Folder\" --quiet,
            // where the trailing \ escaped the quote). Refuse it before anything changes.
            if (folder != null && folder.IndexOfAny(Path.GetInvalidPathChars().Append('"').Append('*').Append('?').ToArray()) >= 0)
                throw new ArgumentException($"\"{folder}\" isn't a valid folder. If it ended in \\ before a closing quote, leave the \\ off.");
            var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder));
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
            var exe = Path.Combine(target, AppName + ".exe");
            log.AppendLine($"From {source}\nTo   {target}");
            bool inPlace = string.Equals(source, target, StringComparison.OrdinalIgnoreCase);
            var marker = Path.Combine(target, InstallFolder.Marker);
            // Uninstall removes the whole folder (if it has install.json), so it must be one of ours: new,
            // empty, an earlier install, or holding only this build's files. Checked before anything
            // changes, including closing a running shelf.
            bool ownFolder;
            if (inPlace)
            {
                // Run from where it already is: only claim the folder (write install.json) if it holds
                // nothing but this build. Otherwise register only, and uninstall leaves the folder alone.
                if (InstallFolder.IsProtected(target))
                    throw new InvalidOperationException($"{target} is a drive or a Windows folder. Choose a folder of its own, like {DefaultFolder}.");
                var build = InstallFolder.BuildFiles(source, listIfNoManifest: false);
                ownFolder = File.Exists(marker) || (build != null && InstallFolder.Foreign(target, build).Count == 0);
                if (!ownFolder) log.AppendLine("Folder holds other files: registering only; uninstall will not remove the folder");
            }
            else
            {
                var build = InstallFolder.BuildFiles(source, listIfNoManifest: true)!;
                if (InstallFolder.Unsafe(target, build, DefaultFolder) is { } why) throw new InvalidOperationException(why);
                ownFolder = true;
            }

            // A running copy (under this name or the old one) would lock its files.
            App.RequestRunningInstanceExit();
            App.RequestRunningInstanceExit(oldName: true);

            if (!inPlace)
            {
                Directory.CreateDirectory(target);
                // Marked as ours before copying, so a failed install can be retried or uninstalled.
                WriteMarker(marker, target);
                int copied = CopyTree(source, target);
                log.AppendLine($"Copied {copied} files");
            }
            if (!File.Exists(exe)) throw new FileNotFoundException("The installed program is missing after copying.", exe);

            Directory.CreateDirectory(Path.GetDirectoryName(StartMenuShortcut)!);
            ShellLink.Create(StartMenuShortcut, exe, workingDir: target);
            log.AppendLine($"Start menu: {StartMenuShortcut}");

            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", AppName);
                key.SetValue("DisplayVersion", AppInfo.Version);
                key.SetValue("Publisher", AppName);
                key.SetValue("InstallLocation", target);
                key.SetValue("DisplayIcon", $"\"{exe}\",0");
                key.SetValue("UninstallString", $"\"{exe}\" --uninstall");
                key.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --quiet");
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                key.SetValue("EstimatedSize", (int)(DirectorySize(target) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            log.AppendLine($"Registered: HKCU\\{UninstallKey}");

            // Keep "start at sign-in" pointing at the installed copy if it was on.
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            {
                if (run?.GetValue(AppName) != null)
                {
                    run.SetValue(AppName, $"\"{exe}\"");
                    log.AppendLine("Start at sign-in now points at the installed copy");
                }
            }

            if (ownFolder) WriteMarker(marker, target);
            log.AppendLine("Done");
            File.AppendAllText(LogPath, log.ToString());
            if (!quiet)
                System.Windows.MessageBox.Show($"{AppName} {AppInfo.Version} is installed in\n{target}\n\nStart it from the Start menu.", AppName);
            return 0;
        }
        catch (Exception ex)
        {
            log.AppendLine("FAILED: " + ex);
            try { File.AppendAllText(LogPath, log.ToString()); } catch { }
            if (!quiet) System.Windows.MessageBox.Show($"Install failed:\n\n{ex.Message}", AppName);
            return 1;
        }
    }

    public static int Uninstall(bool quiet)
    {
        var folder = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');
        if (!quiet && System.Windows.MessageBox.Show(
                $"Uninstall {AppName} from\n{folder}?\n\nYour library of shortcuts and your settings are kept.",
                AppName, System.Windows.MessageBoxButton.OKCancel) != System.Windows.MessageBoxResult.OK)
            return 2;
        try
        {
            App.RequestRunningInstanceExit();
            if (File.Exists(StartMenuShortcut)) File.Delete(StartMenuShortcut);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
                if (run?.GetValue(AppName) != null) run.DeleteValue(AppName);

            // This exe is running from the folder, so the folder is removed just after we exit. Only a
            // folder --install made (it has install.json) and never a drive root or a personal folder.
            if (File.Exists(Path.Combine(folder, InstallFolder.Marker)) && !InstallFolder.IsProtected(folder))
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{folder}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                });
            File.AppendAllText(LogPath, $"[{DateTime.Now:u}] Uninstalled from {folder}\n");
            return 0;
        }
        catch (Exception ex)
        {
            if (!quiet) System.Windows.MessageBox.Show($"Uninstall failed:\n\n{ex.Message}", AppName);
            return 1;
        }
    }

    static void WriteMarker(string marker, string target) =>
        File.WriteAllText(marker,
            $"{{ \"version\": \"{AppInfo.Version}\", \"installedAt\": \"{DateTime.Now:o}\", \"folder\": \"{target.Replace("\\", "\\\\")}\" }}");

    /// <summary>Copies a published build, retrying briefly on files still locked by an exiting copy.</summary>
    static int CopyTree(string from, string to)
    {
        int n = 0;
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, file));
            for (int attempt = 0; ; attempt++)
            {
                try { File.Copy(file, dest, overwrite: true); n++; break; }
                catch (IOException) when (attempt < 20) { Thread.Sleep(250); }
            }
        }
        return n;
    }

    static long DirectorySize(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
}
