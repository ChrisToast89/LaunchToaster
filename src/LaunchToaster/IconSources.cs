using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LaunchToaster.Core;

namespace LaunchToaster;

/// <summary>
/// Decides which icon an app shows: one picked for it by hand, else a matching icon from an icon
/// pack, else its own. Read from the icon-loading thread, so it works from an immutable snapshot.
/// </summary>
static class IconSources
{
    sealed record Snapshot(Dictionary<string, string> Chosen, IconPack[] Packs, bool Match);

    static volatile Snapshot _snap = new(new(StringComparer.OrdinalIgnoreCase), Array.Empty<IconPack>(), false);

    public static IReadOnlyList<IconPack> Packs => _snap.Packs;

    /// <summary>Pack icons named after an app are used automatically.</summary>
    public static bool Matching => _snap.Match;

    /// <summary>Takes the current choices and (re)reads the icon packs. Call after any change, then reload icons.</summary>
    public static void Configure(ShelfSettings settings)
    {
        var packs = settings.IconPacks.Where(Directory.Exists).Select(IconPack.Load).ToArray();
        _snap = new Snapshot(new Dictionary<string, string>(settings.AppIcons, StringComparer.OrdinalIgnoreCase), packs, settings.MatchIconPacks);
        IconLoader.ForgetAll();
    }

    /// <summary>The icon spec to use for a shortcut instead of its own icon; null to use its own.</summary>
    public static string? For(string shortcutPath)
    {
        // Only apps and shortcuts take a chosen or pack icon; a sub-folder keeps its own.
        if (!Library.IsItemExtension(shortcutPath) || Directory.Exists(shortcutPath)) return null;
        var snap = _snap;
        var fileName = Path.GetFileName(shortcutPath);
        if (snap.Chosen.TryGetValue(fileName, out var chosen) && IconFileExists(chosen)) return chosen;
        if (!snap.Match || snap.Packs.Length == 0) return null;

        var name = Path.GetFileNameWithoutExtension(shortcutPath);
        string? exe = null;
        foreach (var pack in snap.Packs)
        {
            if (pack.Match(name) is { } byName) return byName;
            exe ??= TargetName(shortcutPath);
            if (exe.Length > 0 && pack.Match(exe) is { } byExe) return byExe;
        }
        return null;
    }

    /// <summary>The icon an app would show from the packs, ignoring any hand-picked one (for the picker).</summary>
    public static string? PackMatch(string shortcutPath)
    {
        var name = Path.GetFileNameWithoutExtension(shortcutPath);
        var exe = TargetName(shortcutPath);
        foreach (var pack in _snap.Packs)
            if (pack.Match(name, exe) is { } m) return m;
        return null;
    }

    static string TargetName(string shortcutPath)
    {
        try
        {
            var (target, _) = ShellLink.ReadTarget(shortcutPath);
            return string.IsNullOrEmpty(target) || target.Contains("::", StringComparison.Ordinal) ? "" : Path.GetFileNameWithoutExtension(target);
        }
        catch { return ""; }
    }

    static bool IconFileExists(string spec) => File.Exists(IconSpec.Parse(spec).File);
}
