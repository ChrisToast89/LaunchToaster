using Microsoft.Win32;

namespace LaunchToaster.Core;

/// <summary>
/// Windows' system desktop icons: This PC, Recycle Bin, Network, Control Panel and your user
/// folder. They aren't files on the desktop, so the Desktop group adds the ones turned on in
/// Windows (Settings > Personalization > Themes > Desktop icon settings). Each is a shell
/// "parsing name" (<c>::{CLSID}</c>), which Explorer opens and the shell draws an icon for.
/// </summary>
public static class DesktopShellItems
{
    public const string ThisPc = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
    public const string RecycleBin = "{645FF040-5081-101B-9F08-00AA002F954E}";
    public const string Network = "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";
    public const string ControlPanel = "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}";
    public const string UserFiles = "{59031A47-3F72-44A7-89C5-5595FE6B30EE}";

    /// <summary>In the order Windows lists them; only the Recycle Bin is on unless you change it.</summary>
    static readonly (string Clsid, bool OnByDefault)[] Known =
    {
        (ThisPc, false), (UserFiles, false), (Network, false), (RecycleBin, true), (ControlPanel, false),
    };

    const string SettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";

    /// <summary>True for a system item's path (<c>::{CLSID}</c>) rather than a file.</summary>
    public static bool IsShellPath(string path) => path.StartsWith("::{", StringComparison.Ordinal);

    public static string PathOf(string clsid) => "::" + clsid;

    public static string NameOf(string clsid) => KnownName(clsid) ?? "Windows item";

    /// <summary>The name of one of the system desktop icons; null for any other CLSID.</summary>
    public static string? KnownName(string clsid) => clsid.ToUpperInvariant() switch
    {
        ThisPc => "This PC",
        RecycleBin => "Recycle Bin",
        Network => "Network",
        ControlPanel => "Control Panel",
        UserFiles => Environment.UserName,
        _ => null,
    };

    /// <summary>The system icons turned on for the desktop, as shelf items.</summary>
    /// <param name="setting">
    /// Windows' value for each icon: 0 shown, 1 hidden, null when never changed (the default
    /// applies). Read from the registry unless a test supplies it.
    /// </param>
    public static List<ShelfItem> Shown(Func<string, int?>? setting = null)
    {
        setting ??= ReadSetting;
        return Known
            .Where(k => setting(k.Clsid) is int v ? v == 0 : k.OnByDefault)
            .Select(k => new ShelfItem(NameOf(k.Clsid), PathOf(k.Clsid)))
            .ToList();
    }

    static int? ReadSetting(string clsid)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            return key?.GetValue(clsid) as int?;
        }
        catch (Exception) { return null; }
    }
}
