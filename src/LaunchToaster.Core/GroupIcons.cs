using System.Text.RegularExpressions;

namespace LaunchToaster.Core;

/// <summary>
/// Default look for group tiles: a glyph from Windows' built-in icon font (Segoe Fluent Icons on
/// Windows 11, Segoe MDL2 Assets on Windows 10, so nothing is bundled) and a color, both picked
/// from the group's name so a group is recognisable without a label.
/// </summary>
public static class GroupIcons
{
    public const string FolderGlyph = "E8B7";
    public const string RecentGlyph = "E823";

    /// <summary>Glyphs offered in the icon picker (hex codepoints), roughly grouped by theme.</summary>
    public static readonly string[] Choices =
    {
        "E943", "E9E9", "EBE8", "E950", "E99A", "E7FC", "EA86", "E7F4", "E790", "E91B", "E722", "E8B9",
        "E714", "E8D6", "EC4F", "E7F6", "E93C", "E774", "E909", "E753", "E715", "E8BD", "E8F2", "E717",
        "E8A5", "E7C3", "E8F1", "E82D", "E7BE", "E9F9", "E8EF", "EADF", "E713", "E770", "E90F", "E7EF",
        "E730", "E72E", "E928", "E9D9", "E95E", "E945", "E749", "E80F", "EA8A", "E77B", "E8D4", "E734",
        "EB51", "E7C1", "E81E", "E781", "E8B7", "E8F4", "E823", "E81C", "E718", "ED54", "E9A9", "E8A1",
    };

    /// <summary>Tile colors: muted enough to sit on any wallpaper, distinct enough to tell apart.</summary>
    public static readonly string[] Palette =
    {
        "#3B78E7", "#8B5CF6", "#D9467A", "#D64545", "#E07B39", "#C9971C", "#3A9E5C", "#1F9C9C", "#5B6B7F",
        "#0E7490", "#B45309", "#9D174D", "#4D7C0F", "#6E56CF", "#2563EB", "#A16207",
    };

    /// <summary>
    /// Automatic colors for a set of groups: each starts from its name's color and moves to the
    /// next unused one on a clash, so neighboring groups don't share a color. Groups with a
    /// color the user picked keep it and reserve it.
    /// </summary>
    public static Dictionary<string, string> AssignColors(IEnumerable<string> groups, Func<string, string?> chosen)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var auto = new List<string>();
        foreach (var g in groups.OrderBy(g => g, StringComparer.OrdinalIgnoreCase))
        {
            if (chosen(g) is string c) { result[g] = c; used.Add(c); }
            else auto.Add(g);
        }
        foreach (var g in auto)
        {
            int i = Array.IndexOf(Palette, ColorFor(g));
            for (int tries = 0; tries < Palette.Length && used.Contains(Palette[i]); tries++) i = (i + 1) % Palette.Length;
            result[g] = Palette[i];
            used.Add(Palette[i]);
        }
        return result;
    }

    static readonly (Regex Pattern, string Glyph)[] ByName =
    {
        (Word("dev|develop\\w*|code|coding|program\\w*|ide|engineering"), "E943"),
        (Word("game|games|gaming|emulat\\w*"), "E7FC"),
        (Word("ai|llm|assistant\\w*"), "E99A"),
        (Word("graphic\\w*|design|art|draw\\w*|paint\\w*|photo\\w*|image\\w*"), "E790"),
        (Word("music|audio|sound"), "E8D6"),
        (Word("media|video\\w*|film|movie\\w*|stream\\w*"), "E714"),
        (Word("internet|web|browser\\w*|online|social|chat|communication\\w*"), "E774"),
        (Word("mail|email"), "E715"),
        (Word("office|document\\w*|work|productiv\\w*|writing|notes"), "E8A5"),
        (Word("desktop"), "E7F4"),   // a monitor: the Desktop group ("Windows desktop" too, so it comes before "windows")
        (Word("system|settings|admin\\w*|windows"), "E713"),
        (Word("util\\w*|tool\\w*|accessor\\w*"), "E90F"),
        (Word("codec\\w*|driver\\w*|filter\\w*"), "E9E9"),
        (Word("3d|print\\w*|cad|maker"), "E749"),
        (Word("security|privacy|vpn"), "E72E"),
        (Word("finance|money|bank\\w*|trading"), "E8EF"),
        (Word("science|education|learning|school"), "E7BE"),
        (Word("health|fitness"), "E95E"),
        (Word("cloud|sync|backup"), "E753"),
        (Word("hardware|device\\w*|peripheral\\w*"), "E950"),
        (Word("favou?rites?|starred"), "E734"),
    };

    static Regex Word(string alternatives) =>
        new($@"(?<![\p{{L}}\p{{N}}])(?:{alternatives})(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string GlyphFor(string groupName)
    {
        foreach (var (pattern, glyph) in ByName)
            if (pattern.IsMatch(groupName)) return glyph;
        return FolderGlyph;
    }

    /// <summary>Same name → same color, every run (not string.GetHashCode, which is randomized per process).</summary>
    public static string ColorFor(string groupName)
    {
        uint h = 2166136261;
        foreach (char c in groupName.ToLowerInvariant()) { h ^= c; h *= 16777619; }
        return Palette[h % (uint)Palette.Length];
    }

    public static string GlyphText(string hex) => char.ConvertFromUtf32(Convert.ToInt32(hex, 16));
}
