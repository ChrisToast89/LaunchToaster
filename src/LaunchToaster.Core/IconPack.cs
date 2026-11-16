using System.IO.Compression;

namespace LaunchToaster.Core;

/// <summary>
/// Where an app's icon comes from: an image or icon file, or one icon inside an icon library
/// (.exe, .dll, .icl), written "file,index" like Windows does.
/// </summary>
public static class IconSpec
{
    public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

    /// <summary>Files that can hold several icons, picked by index.</summary>
    public static readonly string[] LibraryExtensions = { ".exe", ".dll", ".icl", ".cpl", ".ocx", ".mun" };

    public static string Format(string file, int index = 0) =>
        index == 0 && !IsLibrary(file) ? file : $"{file},{index}";

    public static (string File, int Index) Parse(string spec)
    {
        int comma = spec.LastIndexOf(',');
        if (comma > 0 && int.TryParse(spec[(comma + 1)..].Trim(), out int index))
            return (spec[..comma].Trim().Trim('"'), index);
        return (spec.Trim().Trim('"'), 0);
    }

    public static bool IsImage(string file) => ImageExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());

    public static bool IsLibrary(string file) => LibraryExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());
}

/// <summary>
/// A folder of icons (.ico and .png, in any subfolders). Icons named after an app ("Firefox.ico",
/// "visual-studio-code.png") are matched to it automatically; any icon can be picked by hand.
/// Stardock IconPackager ".ip" packages are zip files of icons and can be imported into one.
/// </summary>
public sealed class IconPack
{
    /// <summary>Icon files the pack offers when picking by hand (libraries are expanded by the picker).</summary>
    static readonly string[] PackExtensions = { ".ico", ".png", ".icl" };
    const int MaxFiles = 20000;

    readonly Dictionary<string, string> _byName = new(StringComparer.Ordinal);

    IconPack(string folder, List<string> files)
    {
        Folder = folder;
        Files = files;
        // .ico before .png: an .ico usually carries several sizes.
        foreach (var f in files.OrderBy(f => Path.GetExtension(f).Equals(".ico", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
        {
            if (Path.GetExtension(f).Equals(".icl", StringComparison.OrdinalIgnoreCase)) continue;
            var key = Normalize(Path.GetFileNameWithoutExtension(f));
            if (key.Length > 0) _byName.TryAdd(key, f);
        }
    }

    public string Folder { get; }

    public string Name => Path.GetFileName(Folder.TrimEnd('\\', '/'));

    /// <summary>Every usable file in the pack, sorted by name.</summary>
    public IReadOnlyList<string> Files { get; }

    public static IconPack Load(string folder)
    {
        var files = new List<string>();
        if (Directory.Exists(folder))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var f in Directory.EnumerateFiles(folder, "*", options))
            {
                if (!PackExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                files.Add(f);
                if (files.Count >= MaxFiles) break;
            }
        }
        files.Sort((a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase));
        return new IconPack(folder, files);
    }

    /// <summary>The pack's icon for the first of <paramref name="names"/> it has one for, if any.</summary>
    public string? Match(params string?[] names)
    {
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (_byName.TryGetValue(Normalize(name), out var file)) return file;
        }
        return null;
    }

    /// <summary>Icons whose file name contains <paramref name="query"/> (ignoring case, spaces and punctuation).</summary>
    public IEnumerable<string> Search(string query)
    {
        var q = Normalize(query);
        return q.Length == 0 ? Files : Files.Where(f => Normalize(Path.GetFileNameWithoutExtension(f)).Contains(q, StringComparison.Ordinal));
    }

    /// <summary>"Visual Studio Code", "visual-studio-code" and "VisualStudioCode" all become "visualstudiocode".</summary>
    public static string Normalize(string name) =>
        new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Where imported packs are unpacked.</summary>
    public static string PacksRoot => Path.Combine(ShelfSettings.ConfigDir, "Icon packs");

    /// <summary>
    /// Unpacks an icon package (.ip, .zip) into its own folder under <paramref name="packsRoot"/>
    /// and returns that folder. Throws <see cref="InvalidDataException"/> if it isn't a zip.
    /// </summary>
    public static string Import(string archive, string packsRoot)
    {
        var name = Library.SafeFileName(Path.GetFileNameWithoutExtension(archive));
        if (name.Length == 0) name = "Icon pack";
        Directory.CreateDirectory(packsRoot);
        var dest = Path.Combine(packsRoot, name);
        for (int n = 2; Directory.Exists(dest); n++) dest = Path.Combine(packsRoot, $"{name} ({n})");
        try
        {
            // ExtractToDirectory refuses entries that would land outside the destination.
            ZipFile.ExtractToDirectory(archive, dest);
        }
        catch
        {
            try { if (Directory.Exists(dest)) Directory.Delete(dest, recursive: true); } catch { }
            throw;
        }
        return dest;
    }
}
