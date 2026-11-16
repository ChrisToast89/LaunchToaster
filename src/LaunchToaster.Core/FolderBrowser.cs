using System.Runtime.InteropServices;

namespace LaunchToaster.Core;

public enum FolderSortKey { Name, Size, Type, Date }

/// <summary>How a sub-folder's contents are ordered. Folders always come first, as in Explorer.</summary>
public sealed record FolderSort(FolderSortKey Key = FolderSortKey.Name, bool Descending = false)
{
    public static readonly FolderSort Default = new();

    /// <summary>
    /// Clicking the current column reverses it; clicking another starts it in its natural direction
    /// (names and types A to Z, sizes and dates largest and newest first, as in Explorer).
    /// </summary>
    public FolderSort Toggle(FolderSortKey key) =>
        key == Key ? this with { Descending = !Descending } : new(key, key is FolderSortKey.Size or FolderSortKey.Date);
}

/// <summary>One file or folder inside a sub-folder.</summary>
public sealed record FolderEntry(string Name, string Path, bool IsFolder, long Size, DateTime Modified)
{
    /// <summary>"Folder", or the file's extension in capitals ("PNG"), or "File" when it has none.</summary>
    public string Type => IsFolder ? "Folder"
        : System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant() is { Length: > 0 } ext ? ext : "File";
}

/// <summary>
/// Sub-folders: a folder inside a group (its files live in the library) or a shortcut to any folder
/// (a live view of, say, Screenshots). Both open inside the group's flyout as a sorted list.
/// </summary>
public static class FolderBrowser
{
    /// <summary>Most entries listed at once; a bigger folder shows these and points to Explorer for the rest.</summary>
    public const int MaxEntries = 500;

    static readonly HashSet<string> ShortcutTypes = new(StringComparer.OrdinalIgnoreCase) { ".lnk", ".url", ".appref-ms" };

    /// <summary>The folder an item opens as a sub-folder: the folder itself, or a shortcut's folder. Null for anything else.</summary>
    public static string? FolderOf(string itemPath)
    {
        if (Directory.Exists(itemPath)) return itemPath;
        if (!itemPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(itemPath)) return null;
        return ShellLink.ReadFolderTarget(itemPath);
    }

    /// <summary>Lists a folder's visible files and folders, sorted; at most <paramref name="max"/>, with the full count.</summary>
    public static (List<FolderEntry> Entries, int Total) Read(string dir, FolderSort sort, int max = MaxEntries)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            RecurseSubdirectories = false,
        };
        var all = new List<FolderEntry>();
        foreach (var fsi in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options))
        {
            if (fsi is DirectoryInfo d)
                all.Add(new FolderEntry(d.Name, d.FullName, true, 0, d.LastWriteTime));
            else if (fsi is FileInfo f)
            {
                // Shortcuts read like apps ("Notes"), other files keep their extension ("notes.txt").
                var name = ShortcutTypes.Contains(f.Extension) ? System.IO.Path.GetFileNameWithoutExtension(f.Name) : f.Name;
                all.Add(new FolderEntry(name, f.FullName, false, f.Length, f.LastWriteTime));
            }
        }
        all.Sort(Comparer(sort));
        return (all.Count > max ? all.GetRange(0, max) : all, all.Count);
    }

    public static Comparison<FolderEntry> Comparer(FolderSort sort)
    {
        int ByName(FolderEntry a, FolderEntry b) => StrCmpLogicalW(a.Name, b.Name);
        int ByKey(FolderEntry a, FolderEntry b) => sort.Key switch
        {
            FolderSortKey.Size => a.Size.CompareTo(b.Size),
            FolderSortKey.Type => string.Compare(a.Type, b.Type, StringComparison.OrdinalIgnoreCase),
            FolderSortKey.Date => a.Modified.CompareTo(b.Modified),
            _ => 0,
        };
        return (a, b) =>
        {
            if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
            int c = ByKey(a, b);
            if (c == 0) c = ByName(a, b);
            return sort.Descending ? -c : c;
        };
    }

    /// <summary>"12 KB", "3.4 MB": the way Explorer rounds.</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes == 0 ? "0 KB" : "1 KB";
        string[] units = { "KB", "MB", "GB", "TB" };
        double v = bytes / 1024.0;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{Math.Ceiling(v):0} {units[u]}" : $"{v:0.#} {units[u]}";
    }

    /// <summary>Time today, month and day this year, the short date before that.</summary>
    public static string FormatDate(DateTime when, DateTime now)
    {
        if (when.Date == now.Date) return when.ToString("t");
        if (when.Year == now.Year) return when.ToString("MMM d");
        return when.ToString("d");
    }

    /// <summary>Windows' "natural" name order: "Shot 2" before "Shot 10", as in Explorer.</summary>
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int StrCmpLogicalW(string a, string b);
}
