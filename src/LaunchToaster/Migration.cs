using System;
using System.IO;
using LaunchToaster.Core;
using Microsoft.Win32;

namespace LaunchToaster;

/// <summary>
/// One-time move from the app's previous name (EdgeShelf) to LaunchToaster. The data part lives
/// in <see cref="DataMigration"/> (tested); this adds the real folders and the sign-in entry.
/// </summary>
static class Migration
{
    const string OldName = "EdgeShelf";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void FromOldName()
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var result = DataMigration.Run(
                Path.Combine(appData, OldName), ShelfSettings.ConfigDir,
                Path.Combine(docs, OldName + " Library"), ShelfSettings.DefaultLibraryPath);
            if (result == null) return;

            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            {
                if (run?.GetValue(OldName) != null)
                {
                    run.DeleteValue(OldName);
                    run.SetValue("LaunchToaster", $"\"{Environment.ProcessPath}\"");
                    result += "Moved the start-at-sign-in entry\n";
                }
            }
            File.AppendAllText(Path.Combine(ShelfSettings.ConfigDir, "migration.log"), $"[{DateTime.Now:u}] From {OldName}\n{result}");
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(ShelfSettings.ConfigDir);
                File.AppendAllText(Path.Combine(ShelfSettings.ConfigDir, "migration.log"), $"[{DateTime.Now:u}] Migration failed: {ex}\n");
            }
            catch { }
        }
    }
}
