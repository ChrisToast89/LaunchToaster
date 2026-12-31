using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LaunchToaster.Core;

public enum SourceKind { Desktop, PublicDesktop, StartMenu, AppsFolder }

public enum PlanAction
{
    /// <summary>Copy the shortcut into the library (Start menu entries; the Start menu is left intact).</summary>
    Copy,
    /// <summary>Move the shortcut off the desktop into the library.</summary>
    Move,
    /// <summary>Create a new shortcut for an app that only exists in the Apps folder (Store apps, Settings, etc.).</summary>
    Create,
    Skip,
}

public sealed class PlanEntry
{
    public string Name { get; set; } = "";

    /// <summary>Category to file it under. Edit this in the plan file to override the guess; "" = Unsorted.</summary>
    public string Category { get; set; } = "";

    public PlanAction Action { get; set; }

    public SourceKind Kind { get; set; }

    /// <summary>The shortcut file, or for AppsFolder entries the app's AUMID.</summary>
    public string Source { get; set; } = "";

    public string? Target { get; set; }

    public string? Note { get; set; }
}

public sealed class OrganizePlan
{
    public DateTime CreatedAt { get; set; }

    public string LibraryPath { get; set; } = "";

    public List<PlanEntry> Entries { get; set; } = new();
}

public sealed class LogEntry
{
    public string Op { get; set; } = "";       // copy | move | create
    public string? Source { get; set; }
    public string Dest { get; set; } = "";
}

public sealed class ApplyResult
{
    public int Done { get; set; }
    public List<string> Errors { get; } = new();
    public string LogPath { get; set; } = "";
}

public sealed class OrganizeOptions
{
    public bool Desktop { get; set; } = true;
    public bool StartMenu { get; set; } = true;
    public bool AppsFolder { get; set; } = true;
}

/// <summary>
/// Builds a reviewable plan for filling the library from the desktop and Start menu, applies it,
/// and undoes it from the log it writes. Nothing touches the disk until <see cref="Apply"/>.
/// </summary>
public static class Organizer
{
    public static string DefaultPlanPath => Path.Combine(ShelfSettings.ConfigDir, "organize-plan.json");
    public static string LogDir => Path.Combine(ShelfSettings.ConfigDir, "logs");

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    static readonly Regex JunkName = new(
        @"(?<![\p{L}\p{N}])(uninstall\w*|remove|readme|read me|release notes|what'?s new|documentation|docs|manual|help|license|licence|website|web site|home ?page|support|faq|changelog|change log|register|activation|eula|reset preferences|report a problem|get started|version check|sample \w+ apps|safe mode)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly HashSet<string> DocExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".md", ".hlp", ".log", ".ini", ".xml",
    };

    /// <summary>True for Start-menu clutter: uninstallers, readmes, help files, vendor web links.</summary>
    public static bool IsJunk(string name, string? target)
    {
        if (JunkName.IsMatch(name)) return true;
        if (string.IsNullOrEmpty(target)) return false;
        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return true;
        if (DocExtensions.Contains(Path.GetExtension(target))) return true;
        var file = Path.GetFileName(target);
        return file.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || file.StartsWith("uninst", StringComparison.OrdinalIgnoreCase);
    }

    public static OrganizePlan BuildPlan(ShelfSettings settings, Categorizer categorizer, OrganizeOptions options)
    {
        var plan = new OrganizePlan { CreatedAt = DateTime.Now, LibraryPath = settings.LibraryPath };
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // What's already in the library, so re-running the organizer doesn't create duplicates.
        if (Directory.Exists(settings.LibraryPath))
            foreach (var file in Directory.EnumerateFiles(settings.LibraryPath, "*", SearchOption.AllDirectories).Where(Library.IsItemFile))
            {
                names.Add(Path.GetFileNameWithoutExtension(file));
                var key = TargetKey(file);
                if (key != null) targets.Add(key);
            }

        bool Seen(string name, string? key) => names.Contains(name) || (key != null && targets.Contains(key));
        void Remember(string name, string? key)
        {
            names.Add(name);
            if (key != null) targets.Add(key);
        }

        if (options.Desktop)
        {
            AddDesktop(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), SourceKind.Desktop);
            AddDesktop(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), SourceKind.PublicDesktop);
        }

        void AddDesktop(string dir, SourceKind kind)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.EnumerateFiles(dir).Where(Library.IsItemFile).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var (target, _) = ShellLink.ReadTarget(file);
                var key = TargetKey(file);
                var entry = new PlanEntry
                {
                    Name = name, Kind = kind, Source = file, Target = NullIfEmpty(target),
                    Category = categorizer.Categorize(name, null, target),
                };
                if (Seen(name, key))
                {
                    entry.Action = PlanAction.Skip;
                    entry.Note = "Already in the library. Safe to delete from the desktop.";
                }
                else
                {
                    entry.Action = PlanAction.Move;
                    if (kind == SourceKind.PublicDesktop)
                        entry.Note = "Public desktop: without admin it's copied and the desktop icon stays.";
                    Remember(name, key);
                }
                plan.Entries.Add(entry);
            }
        }

        if (options.StartMenu)
        {
            foreach (var root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                         Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                     })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                             .Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                             .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var rel = Path.GetRelativePath(root, Path.GetDirectoryName(file)!);
                    var hint = rel == "." ? null : rel.Split(Path.DirectorySeparatorChar)[0];
                    if (string.Equals(hint, "Startup", StringComparison.OrdinalIgnoreCase)) continue;

                    var name = Path.GetFileNameWithoutExtension(file);
                    var (target, _) = ShellLink.ReadTarget(file);
                    if (IsJunk(name, target)) continue;
                    var key = TargetKey(file);
                    if (Seen(name, key)) continue;
                    Remember(name, key);
                    plan.Entries.Add(new PlanEntry
                    {
                        Name = name, Kind = SourceKind.StartMenu, Source = file, Target = NullIfEmpty(target),
                        Action = PlanAction.Copy, Category = categorizer.Categorize(name, hint, target),
                    });
                }
            }
        }

        if (options.AppsFolder)
        {
            foreach (var (name, aumid) in AppsFolder.Enumerate())
            {
                if (IsJunk(name, null) || Seen(name, null)) continue;
                Remember(name, null);
                plan.Entries.Add(new PlanEntry
                {
                    Name = name, Kind = SourceKind.AppsFolder, Source = aumid,
                    Action = PlanAction.Create, Category = categorizer.Categorize(name, null, null),
                });
            }
        }

        return plan;
    }

    static string? NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

    /// <summary>Identity of what a shortcut launches, used to spot the same app under different names.</summary>
    static string? TargetKey(string shortcut)
    {
        var (target, args) = ShellLink.ReadTarget(shortcut);
        if (string.IsNullOrEmpty(target)) return null;
        // Many unrelated apps launch through the same host with different arguments.
        return (target + "|" + args).Trim().ToLowerInvariant();
    }

    public static void SavePlan(OrganizePlan plan, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(plan, JsonOptions));
    }

    public static OrganizePlan LoadPlan(string path) =>
        JsonSerializer.Deserialize<OrganizePlan>(File.ReadAllText(path), JsonOptions)
        ?? throw new InvalidDataException("Plan file is empty.");

    public static ApplyResult Apply(OrganizePlan plan)
    {
        var result = new ApplyResult();
        var log = new List<LogEntry>();
        Library.EnsureExists(plan.LibraryPath);

        foreach (var e in plan.Entries.Where(e => e.Action != PlanAction.Skip))
        {
            try
            {
                var category = Library.SafeFileName(e.Category ?? "");
                var dir = string.IsNullOrWhiteSpace(e.Category) || category.Equals(Library.UnsortedName, StringComparison.OrdinalIgnoreCase)
                    ? plan.LibraryPath
                    : Path.Combine(plan.LibraryPath, category);
                Directory.CreateDirectory(dir);

                switch (e.Action)
                {
                    case PlanAction.Copy:
                    {
                        var dest = Library.UniquePath(dir, Path.GetFileName(e.Source));
                        File.Copy(e.Source, dest);
                        log.Add(new LogEntry { Op = "copy", Source = e.Source, Dest = dest });
                        break;
                    }
                    case PlanAction.Move:
                    {
                        var dest = Library.UniquePath(dir, Path.GetFileName(e.Source));
                        try
                        {
                            File.Move(e.Source, dest);
                            log.Add(new LogEntry { Op = "move", Source = e.Source, Dest = dest });
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // Public-desktop shortcuts need admin to remove. Still get the app into
                            // the library; the desktop copy stays until removed by hand.
                            File.Copy(e.Source, dest);
                            log.Add(new LogEntry { Op = "copy", Source = e.Source, Dest = dest });
                            result.Errors.Add($"{e.Name}: added to the library, but it couldn't be removed from the desktop (needs admin)");
                            result.Done++;
                            continue;
                        }
                        break;
                    }
                    case PlanAction.Create:
                    {
                        var dest = Library.UniquePath(dir, Library.SafeFileName(e.Name) + ".lnk");
                        ShellLink.CreateFromParsingName(dest, @"shell:AppsFolder\" + e.Source);
                        log.Add(new LogEntry { Op = "create", Source = e.Source, Dest = dest });
                        break;
                    }
                }
                result.Done++;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{e.Name}: {ex.Message}");
            }
        }

        Directory.CreateDirectory(LogDir);
        result.LogPath = Path.Combine(LogDir, $"organize-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(result.LogPath, JsonSerializer.Serialize(log, JsonOptions));
        return result;
    }

    public static string? LatestLog() =>
        Directory.Exists(LogDir)
            ? Directory.EnumerateFiles(LogDir, "organize-*.json").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault()
            : null;

    /// <summary>Reverses a run: moved shortcuts go back where they were, copies and created shortcuts are deleted.</summary>
    public static ApplyResult Undo(string logPath)
    {
        var result = new ApplyResult { LogPath = logPath };
        var log = JsonSerializer.Deserialize<List<LogEntry>>(File.ReadAllText(logPath), JsonOptions) ?? new();
        for (int i = log.Count - 1; i >= 0; i--)
        {
            var e = log[i];
            try
            {
                if (!File.Exists(e.Dest)) continue;
                if (e.Op == "move" && e.Source != null)
                {
                    if (File.Exists(e.Source)) throw new IOException($"{e.Source} already exists");
                    File.Move(e.Dest, e.Source);
                }
                else
                {
                    File.Delete(e.Dest);
                }
                result.Done++;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{Path.GetFileName(e.Dest)}: {ex.Message}");
            }
        }
        File.Move(logPath, logPath + ".undone", overwrite: true);
        return result;
    }
}

/// <summary>Lists apps in the shell's Apps folder that have no shortcut file (Store apps, Settings, etc.).</summary>
public static class AppsFolder
{
    // Apps backed by a real file have an ID with a backslash (or a KNOWNFOLDERID prefix);
    // the import picks those up from the Start menu folders instead.
    public static List<(string Name, string Aumid)> Enumerate() =>
        EnumerateAll().Where(a => !a.Id.Contains('\\') && !a.Id.Contains("://")).ToList();

    /// <summary>
    /// Everything in Start's "All apps" list: each app's name and its ID in the Apps folder.
    /// <c>shell:AppsFolder\{ID}</c> launches it. Needs an STA thread.
    /// </summary>
    public static List<(string Name, string Id)> EnumerateAll()
    {
        var list = new List<(string, string)>();
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type == null) return list;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        if (folder == null) return list;
        foreach (dynamic item in folder.Items())
        {
            string name = item.Name;
            string path = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
            list.Add((name, path));
        }
        return list;
    }
}
