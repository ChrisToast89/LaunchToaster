using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LaunchToaster.Core;

/// <summary>
/// Decides which folders --install may use and --uninstall may remove. Uninstall deletes the whole
/// folder, so a folder counts as ours only if it is new or empty, was made by --install (it has
/// install.json), or holds nothing but files of a LaunchToaster build (a half-finished install, or
/// one made by the setup exe).
/// </summary>
public static class InstallFolder
{
    public const string Marker = "install.json";
    /// <summary>Written by tools\publish.ps1: every file of the build, one relative path per line.</summary>
    public const string Manifest = "build-files.txt";

    /// <summary>Files that belong to an install but not to the build: our marker and Inno Setup's uninstaller.</summary>
    static bool IsInstallExtra(string relative) =>
        relative.Equals(Marker, StringComparison.OrdinalIgnoreCase)
        || (!relative.Contains('\\') && relative.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
            && (relative.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || relative.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The build's files: the manifest in buildDir if there is one, else (when listIfNoManifest) everything in it.</summary>
    public static HashSet<string>? BuildFiles(string buildDir, bool listIfNoManifest)
    {
        var manifest = Path.Combine(buildDir, Manifest);
        if (File.Exists(manifest))
            return new HashSet<string>(File.ReadAllLines(manifest).Select(l => l.Trim()).Where(l => l.Length > 0), StringComparer.OrdinalIgnoreCase);
        return listIfNoManifest ? new HashSet<string>(Files(buildDir), StringComparer.OrdinalIgnoreCase) : null;
    }

    /// <summary>Files in folder (relative paths) that are neither part of the build nor install bookkeeping.</summary>
    public static List<string> Foreign(string folder, ISet<string> build) =>
        Directory.Exists(folder)
            ? Files(folder).Where(f => !build.Contains(f) && !IsInstallExtra(f)).ToList()
            : new List<string>();

    /// <summary>Why target can't be installed into; null if it can. build: the files being installed.</summary>
    public static string? Unsafe(string target, ISet<string> build, string suggestion)
    {
        if (IsProtected(target))
            return $"{target} is a drive or a Windows folder. Choose a folder of its own, like {suggestion}.";
        if (File.Exists(Path.Combine(target, Marker))) return null;
        var foreign = Foreign(target, build);
        if (foreign.Count > 0)
            return $"{target} already has other files in it (like {foreign[0]}), and uninstalling would remove them. Choose a new or empty folder.";
        return null;
    }

    /// <summary>Drive roots and the folders Windows keeps for you and itself: never install into or remove these.</summary>
    public static bool IsProtected(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Path.GetPathRoot(full)?.TrimEnd('\\').Equals(full.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) == true) return true;
        var special = new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.System, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.Programs, Environment.SpecialFolder.StartMenu,
        };
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return special.Select(Environment.GetFolderPath).Append(downloads).Append(Path.Combine(local, "Programs"))
            .Where(p => !string.IsNullOrEmpty(p))
            .Any(p => p.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase));
    }

    static IEnumerable<string> Files(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f));
}
