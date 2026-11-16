using System.Text.Json;

namespace LaunchToaster.Core;

public sealed class UsageRecord
{
    public int Count { get; set; }
    public DateTime LastUsed { get; set; }
}

/// <summary>
/// Launch history, kept locally in %APPDATA%\LaunchToaster\usage.json. Feeds the Recent section and
/// breaks ties in search. Keyed by shortcut file name so it survives moving an app between sections.
/// </summary>
public sealed class UsageStore
{
    readonly string _path;
    readonly Dictionary<string, UsageRecord> _records;

    public UsageStore(string? path = null)
    {
        _path = path ?? Path.Combine(ShelfSettings.ConfigDir, "usage.json");
        _records = Load(_path);
    }

    static Dictionary<string, UsageRecord> Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, UsageRecord>>(File.ReadAllText(path));
                if (d != null) return new Dictionary<string, UsageRecord>(d, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    public static string KeyFor(string itemPath) => Path.GetFileName(itemPath);

    public void RecordLaunch(string itemPath, DateTime? when = null)
    {
        var key = KeyFor(itemPath);
        if (!_records.TryGetValue(key, out var r)) _records[key] = r = new UsageRecord();
        r.Count++;
        r.LastUsed = when ?? DateTime.Now;
        Save();
    }

    public int CountFor(string itemPath) => _records.TryGetValue(KeyFor(itemPath), out var r) ? r.Count : 0;

    /// <summary>The <paramref name="count"/> most recently launched of <paramref name="candidates"/>.</summary>
    public List<string> Recent(IEnumerable<string> candidates, int count) =>
        candidates
            .Select(p => (Path: p, Rec: _records.TryGetValue(KeyFor(p), out var r) ? r : null))
            .Where(x => x.Rec != null)
            .GroupBy(x => KeyFor(x.Path), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(x => x.Rec!.LastUsed)
            .Take(count)
            .Select(x => x.Path)
            .ToList();

    public void Rename(string oldPath, string newPath)
    {
        var from = KeyFor(oldPath);
        if (!_records.Remove(from, out var r)) return;
        _records[KeyFor(newPath)] = r;
        Save();
    }

    public void Clear()
    {
        _records.Clear();
        Save();
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_records));
        }
        catch { }
    }
}
