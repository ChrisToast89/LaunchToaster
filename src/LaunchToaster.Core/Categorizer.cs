using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaunchToaster.Core;

public sealed class CategoryRule
{
    public string Category { get; set; } = "";

    /// <summary>Whole-word matches against the app name and its Start-menu folder.</summary>
    public List<string> Keywords { get; set; } = new();

    /// <summary>Substring matches against the shortcut's target path. Checked before any keywords.</summary>
    public List<string> PathContains { get; set; } = new();
}

/// <summary>
/// Guesses a section for an app. Rules are editable in %APPDATA%\LaunchToaster\categories.json;
/// the first rule that matches wins, so order matters. No match means "Unsorted".
/// </summary>
public sealed class Categorizer
{
    public static string RulesPath => Path.Combine(ShelfSettings.ConfigDir, "categories.json");

    readonly List<(CategoryRule Rule, Regex? Words)> _rules;

    public IReadOnlyList<CategoryRule> Rules => _rules.Select(r => r.Rule).ToList();

    public Categorizer(IEnumerable<CategoryRule> rules)
    {
        _rules = rules.Select(r => (r, BuildRegex(r.Keywords))).ToList();
    }

    static Regex? BuildRegex(List<string> keywords)
    {
        var parts = keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => Regex.Escape(k.Trim())).ToList();
        if (parts.Count == 0) return null;
        return new Regex($@"(?<![\p{{L}}\p{{N}}])(?:{string.Join("|", parts)})(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    /// <param name="name">Display name of the app.</param>
    /// <param name="folderHint">Start-menu subfolder it came from, if any (often the vendor or suite).</param>
    /// <param name="target">Target path of the shortcut, if known.</param>
    /// <returns>A category name, or "" when nothing matched.</returns>
    public string Categorize(string name, string? folderHint, string? target)
    {
        if (!string.IsNullOrEmpty(target))
            foreach (var (rule, _) in _rules)
                if (rule.PathContains.Any(p => target.Contains(p, StringComparison.OrdinalIgnoreCase)))
                    return rule.Category;

        var hay = string.IsNullOrEmpty(folderHint) ? name : $"{name} | {folderHint}";
        foreach (var (rule, words) in _rules)
            if (words != null && words.IsMatch(name))
                return rule.Category;
        if (hay != name)
            foreach (var (rule, words) in _rules)
                if (words != null && words.IsMatch(hay))
                    return rule.Category;
        return "";
    }

    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Loads the user's rules, writing the defaults there first if the file doesn't exist.</summary>
    public static Categorizer LoadOrCreate(string? path = null)
    {
        path ??= RulesPath;
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(DefaultRules(), JsonOptions));
        }
        var rules = JsonSerializer.Deserialize<List<CategoryRule>>(File.ReadAllText(path), JsonOptions) ?? DefaultRules();
        return new Categorizer(rules);
    }

    public static List<CategoryRule> DefaultRules() => new()
    {
        new() { Category = "Games",
            PathContains = { @"\steamapps\", @"\Epic Games\", @"\GOG Galaxy\Games\", @"\GOG Games\", @"\Riot Games\", @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\XboxGames\", @"\Battle.net\", "steam://", "com.epicgames.launcher://" },
            Keywords = { "Steam", "Epic Games Launcher", "GOG Galaxy", "Battle.net", "Ubisoft Connect", "EA app", "Xbox", "itch", "Minecraft", "Solitaire", "RetroArch", "Playnite", "LaunchBox", "Big Box", "Game Bar" } },
        new() { Category = "Codecs",
            Keywords = { "LAV Audio", "LAV Video", "LAV Splitter", "madVR", "x264 VFW", "Xvid VFW", "DirectVobSub", "MPC Video Renderer", "GraphStudioNext", "Codec Tweak Tool", "K-Lite", "ffdshow" } },
        new() { Category = "AI",
            Keywords = { "Claude", "ChatGPT", "Copilot", "Ollama", "LM Studio", "ComfyUI", "Stable Diffusion", "Gemini", "Perplexity", "Jan", "GPT4All", "Pinokio", "OpenCode", "Grok" } },
        new() { Category = "3D and Printing",
            Keywords = { "Bambu Studio", "CHITUBOX", "LycheeSlicer", "Lychee Slicer", "PrusaSlicer", "OrcaSlicer", "Cura", "UltiMaker Cura", "Print 3D", "3D Builder", "3D Viewer", "OpenSCAD", "Fusion", "Autodesk Fusion", "Fusion 360", "SketchUp", "Meshmixer", "FreeCAD", "Tinkercad", "Simplify3D" } },
        new() { Category = "Development",
            Keywords = { "Visual Studio", "Visual Studio Code", "VS Code", "Git", "Git Bash", "Git GUI", "GitHub Desktop", "GitKraken", "SourceTree", "Docker", "Docker Desktop", "Postman", "Insomnia", "Node.js", "Python", "IDLE", "JetBrains", "IntelliJ", "PyCharm", "Rider", "WebStorm", "GoLand", "CLion", "Android Studio", "SQL Server Management Studio", "SSMS", "DBeaver", "HeidiSQL", "MySQL Workbench", "pgAdmin", "PowerShell", "Windows Terminal", "Terminal", "WSL", "Ubuntu", "Debian", "CMake", "Notepad++", "Sublime Text", "Cursor", "Windsurf", "Zed", "Wireshark", "Fiddler", "PuTTY", "WinSCP", "FileZilla", "Beyond Compare", "WinMerge", "Developer Command Prompt", "Developer PowerShell", "Native Tools", "Cross Tools", "Application Verifier", "App Cert Kit", "Windows Performance Analyzer", "Windows Performance Recorder", "Software Development Kit", "GPUView", "Debuggable Package Manager", "Tools for Desktop Apps", "Tools for UWP Apps", "Assembler", "Unity", "Unity Hub", "Unreal Engine", "Godot", "Arduino", "MSYS2", "Cygwin", "WinUAE", "FS-UAE", "Hex Editor", "HxD", "Ghidra", "IDA", "x64dbg" } },
        new() { Category = "Graphics",
            Keywords = { "Photoshop", "Illustrator", "Lightroom", "InDesign", "GIMP", "Krita", "Inkscape", "Paint.NET", "Paint", "Paint 3D", "Blender", "Affinity Photo", "Affinity Designer", "Affinity Publisher", "Figma", "darktable", "RawTherapee", "IrfanView", "XnView", "XnView MP", "ZBrush", "DesignDoll", "Doll Poser", "Substance", "Houdini", "Maya", "3ds Max", "Cinema 4D", "Marvelous Designer", "Daz Studio", "PureRef", "Aseprite", "Pixelorama", "Upscayl", "Topaz Photo", "Topaz Gigapixel" } },
        new() { Category = "Media",
            Keywords = { "DaVinci Resolve", "Premiere", "Premiere Pro", "After Effects", "Audition", "Media Encoder", "Audacity", "REAPER", "FL Studio", "Ableton", "Ableton Live", "Bitwig", "Cubase", "OBS", "OBS Studio", "VLC", "VLC media player", "MPC-HC", "MPC-BE", "PotPlayer", "mpv", "HandBrake", "Shotcut", "Kdenlive", "Spotify", "iTunes", "Media Player", "Windows Media Player", "foobar2000", "MusicBee", "Mp3tag", "CapCut", "Topaz Video", "Clipchamp", "Photos", "Camera", "Sound Recorder", "Voice Recorder", "Movies & TV", "Plex", "Jellyfin", "Kodi", "Avidemux", "MKVToolNix", "LosslessCut", "Voicemeeter", "DaVinci", "Fairlight", "Bandicut", "Bandicam", "4K Video Downloader", "Video2X", "MediaInfo", "MuseHub", "MPK mini", "FamiStudio", "Media Player Classic" } },
        new() { Category = "Office",
            Keywords = { "Word", "Excel", "PowerPoint", "Outlook", "OneNote", "Access", "Publisher", "Project", "Visio", "LibreOffice", "OpenOffice", "Acrobat", "Adobe Acrobat", "Acrobat Reader", "SumatraPDF", "Foxit", "PDF", "Obsidian", "Notion", "Evernote", "Joplin", "Teams", "Microsoft Teams", "WordPad", "Mail", "Calendar", "To Do", "Microsoft To Do", "Office", "Scrivener", "Calibre", "Kindle" } },
        new() { Category = "Internet",
            Keywords = { "Chrome", "Google Chrome", "Firefox", "Microsoft Edge", "Edge", "Brave", "Opera", "Opera GX", "Vivaldi", "Tor Browser", "Arc", "Zen", "Zen Browser", "Google Chat", "Proton Mail", "Discord", "Slack", "Zoom", "Telegram", "WhatsApp", "Signal", "Thunderbird", "qBittorrent", "Transmission", "Dropbox", "Google Drive", "OneDrive", "iCloud", "Skype", "Messenger" } },
        new() { Category = "Utilities",
            Keywords = { "7-Zip", "WinRAR", "PeaZip", "Bandizip", "Everything", "PowerToys", "ShareX", "Greenshot", "Snipping Tool", "Calculator", "Notepad", "KeePass", "KeePassXC", "Bitwarden", "1Password", "CCleaner", "Revo Uninstaller", "TreeSize", "WinDirStat", "WizTree", "Rufus", "balenaEtcher", "Ventoy", "AutoHotkey", "Ditto", "f.lux", "CrystalDiskInfo", "CrystalDiskMark", "CPU-Z", "GPU-Z", "HWiNFO", "HWMonitor", "MSI Afterburner", "Logitech", "Logi Options", "G HUB", "Razer Synapse", "iCUE", "NVIDIA", "NVIDIA App", "AMD Software", "Clock", "Alarms", "Sticky Notes", "Microsoft Store", "Accessories", "Windows Accessories", "Total Commander", "Directory Opus", "Files", "Free Download Manager", "JDownloader", "Macrium", "Veeam", "Samsung Magician", "Phone Link", "Character Map", "Fences", "RoboForm", "Weather", "Search Box" } },
        new() { Category = "System",
            Keywords = { "Control Panel", "Settings", "Task Manager", "Device Manager", "Registry Editor", "regedit", "Command Prompt", "Disk Management", "Disk Cleanup", "Event Viewer", "Services", "System Information", "Resource Monitor", "Performance Monitor", "Windows Tools", "Administrative Tools", "Windows System", "System Tools", "File Explorer", "Remote Desktop", "Remote Desktop Connection", "Hyper-V", "Hyper-V Manager", "Windows Security", "Recovery Drive", "Magnifier", "Narrator", "On-Screen Keyboard", "Accessibility", "Computer Management", "Task Scheduler", "Windows PowerShell ISE", "ODBC", "Defragment", "Print Management", "Windows Backup", "Get Help", "Tips", "Quick Assist", "Windows Media Player Legacy", "Steps Recorder", "Windows Fax and Scan", "Dev Home", "Run", "Local Security Policy", "Configure Automatic Updates", "Mixed Reality Portal" } },
    };
}
