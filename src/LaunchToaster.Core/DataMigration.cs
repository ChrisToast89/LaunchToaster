using System.Text;
using System.Text.RegularExpressions;

namespace LaunchToaster.Core;

/// <summary>
/// Moves the app's data after a rename: copies the settings folder (the old one stays as a backup),
/// renames the library folder if it was at the old default place, and repoints import logs at it.
/// Paths are parameters so this can be tested against throwaway folders.
/// </summary>
public static class DataMigration
{
    /// <returns>What was done, for the migration log; null when there was nothing to migrate.</returns>
    public static string? Run(string oldConfig, string newConfig, string oldLibrary, string newLibrary)
    {
        if (!Directory.Exists(oldConfig) || Directory.Exists(newConfig)) return null;

        var log = new StringBuilder();
        CopyDirectory(oldConfig, newConfig);
        log.AppendLine($"Copied settings {oldConfig} -> {newConfig}");

        var settingsPath = Path.Combine(newConfig, "settings.json");
        var settings = ShelfSettings.Load(settingsPath);
        if (SamePath(settings.LibraryPath, oldLibrary) && Directory.Exists(oldLibrary) && !Directory.Exists(newLibrary))
        {
            try
            {
                Directory.Move(oldLibrary, newLibrary);
                settings.LibraryPath = newLibrary;
                settings.Save(settingsPath);
                RewriteLogs(Path.Combine(newConfig, "logs"), oldLibrary, newLibrary);
                log.AppendLine($"Renamed library {oldLibrary} -> {newLibrary}");
            }
            catch (Exception ex)
            {
                // E.g. the folder is open in Explorer. The library keeps working where it is.
                log.AppendLine($"Left the library at {oldLibrary} ({ex.Message})");
            }
        }
        return log.ToString();
    }

    static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: false);
        foreach (var dir in Directory.EnumerateDirectories(from))
            CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    /// <summary>Import logs hold absolute (JSON-escaped) paths; point them at the renamed library so "Undo last import" still works.</summary>
    static void RewriteLogs(string logDir, string oldLibrary, string newLibrary)
    {
        if (!Directory.Exists(logDir)) return;
        static string Json(string p) => p.Replace("\\", "\\\\");
        foreach (var file in Directory.EnumerateFiles(logDir, "*.json*"))
        {
            var text = File.ReadAllText(file);
            var updated = Regex.Replace(text, Regex.Escape(Json(oldLibrary)), Json(newLibrary).Replace("$", "$$"), RegexOptions.IgnoreCase);
            if (updated != text) File.WriteAllText(file, updated);
        }
    }
}
