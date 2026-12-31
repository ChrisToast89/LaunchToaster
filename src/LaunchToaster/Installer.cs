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
            var target = Path.GetFullPath(string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder);
            var source = Path.GetFullPath(AppContext.BaseDirectory);
            var exe = Path.Combine(target, AppName + ".exe");
            log.AppendLine($"From {source}\nTo   {target}");
            bool inPlace = string.Equals(source.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            // Uninstall removes the whole folder, so it must be one of ours: new, empty, or an earlier install.
            // Checked before anything changes, including closing a running shelf.
            if (!inPlace && UnsafeFolder(target) is { } why) throw new InvalidOperationException(why);

            // A running copy (under this name or the old one) would lock its files.
            App.RequestRunningInstanceExit();
            App.RequestRunningInstanceExit(oldName: true);

            if (!inPlace)
            {
                Directory.CreateDirectory(target);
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

            File.WriteAllText(Path.Combine(target, "install.json"),
                $"{{ \"version\": \"{AppInfo.Version}\", \"installedAt\": \"{DateTime.Now:o}\", \"folder\": \"{target.Replace("\\", "\\\\")}\" }}");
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
            if (File.Exists(Path.Combine(folder, "install.json")) && !IsProtected(folder))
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

    /// <summary>Why a folder can't be installed into (it holds other files, or is a drive root or a personal folder); null if it can.</summary>
    static string? UnsafeFolder(string target)
    {
        if (IsProtected(target))
            return $"{target} is a drive or a Windows folder. Choose a folder of its own, like {DefaultFolder}.";
        if (Directory.Exists(target) && !File.Exists(Path.Combine(target, "install.json"))
            && Directory.EnumerateFileSystemEntries(target).Any())
            return $"{target} already has other files in it, and uninstalling would remove them. Choose a new or empty folder.";
        return null;
    }

    /// <summary>Drive roots and the folders Windows keeps for you and itself: never install into or remove these.</summary>
    static bool IsProtected(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd('\\');
        if (Path.GetPathRoot(full)?.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase) == true) return true;
        var special = new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.System, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.Programs, Environment.SpecialFolder.StartMenu,
        };
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return special.Select(Environment.GetFolderPath).Append(downloads).Append(Path.GetDirectoryName(DefaultFolder)!)
            .Where(p => !string.IsNullOrEmpty(p))
            .Any(p => p.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase));
    }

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
