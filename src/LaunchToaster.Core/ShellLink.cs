using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace LaunchToaster.Core;

/// <summary>Reads and writes Windows .lnk shortcuts through the shell's IShellLink COM object.</summary>
public static class ShellLink
{
    /// <summary>Creates a shortcut to a file, folder or program.</summary>
    public static void Create(string linkPath, string target, string? arguments = null, string? workingDir = null)
    {
        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(target);
            if (!string.IsNullOrEmpty(arguments)) link.SetArguments(arguments);
            workingDir ??= File.Exists(target) ? Path.GetDirectoryName(target) : null;
            if (!string.IsNullOrEmpty(workingDir)) link.SetWorkingDirectory(workingDir);
            ((IPersistFile)link).Save(linkPath, true);
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    /// <summary>
    /// Creates a shortcut to a shell item by parsing name, e.g. "shell:AppsFolder\{AUMID}" for a
    /// Store app. This is the same kind of shortcut Explorer makes when you drag an app out of
    /// the Apps folder, so it launches the app and shows its real icon.
    /// </summary>
    public static void CreateFromParsingName(string linkPath, string parsingName)
    {
        int hr = SHParseDisplayName(parsingName, IntPtr.Zero, out var pidl, 0, out _);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetIDList(pidl);
            ((IPersistFile)link).Save(linkPath, true);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
            Marshal.FreeCoTaskMem(pidl);
        }
    }

    /// <summary>The name the shell shows for an item given by parsing name (an app's name in Start, "This PC"). Null when it can't tell.</summary>
    public static string? DisplayNameOf(string parsingName)
    {
        if (SHParseDisplayName(parsingName, IntPtr.Zero, out var pidl, 0, out _) != 0) return null;
        try
        {
            if (SHGetNameFromIDList(pidl, SIGDN_NORMALDISPLAY, out var name) != 0 || name == IntPtr.Zero) return null;
            var text = Marshal.PtrToStringUni(name);
            Marshal.FreeCoTaskMem(name);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    /// <summary>
    /// The file a desktop app's Apps-folder ID points at: the ID is either a full path or a known
    /// folder's GUID plus a path inside it ("{6D809377-...}\Vendor\app.exe"). Null for Store apps and links.
    /// </summary>
    public static string? AppIdFilePath(string appId)
    {
        if (appId.Contains("://")) return null;
        if (appId.StartsWith('{') && appId.IndexOf("}\\", StringComparison.Ordinal) is int end and > 0
            && Guid.TryParse(appId[..(end + 1)], out var folderId))
        {
            if (SHGetKnownFolderPath(folderId, 0, IntPtr.Zero, out var dir) != 0 || dir == IntPtr.Zero) return null;
            try { return Path.Combine(Marshal.PtrToStringUni(dir)!, appId[(end + 2)..]); }
            finally { Marshal.FreeCoTaskMem(dir); }
        }
        return Path.IsPathFullyQualified(appId) ? appId : null;
    }

    /// <summary>
    /// Whether the shortcut at linkPath already opens the app given by source (a file, or a
    /// shell:AppsFolder path): same app ID, same target file, or the same name for an Apps-folder app.
    /// </summary>
    public static bool PointsAtSameApp(string linkPath, string source)
    {
        const string apps = @"shell:AppsFolder\";
        if (source.StartsWith(apps, StringComparison.OrdinalIgnoreCase))
        {
            var appId = source[apps.Length..];
            if (string.Equals(ReadAppId(linkPath), appId, StringComparison.OrdinalIgnoreCase)) return true;
            if (AppIdFilePath(appId) is { } file && ReadTarget(linkPath).Target.Equals(file, StringComparison.OrdinalIgnoreCase)) return true;
            return DisplayNameOf(source) is { } name
                   && Path.GetFileName(linkPath).Equals(Library.SafeFileName(name) + ".lnk", StringComparison.OrdinalIgnoreCase);
        }
        if (Path.GetFileName(linkPath).Equals(Path.GetFileName(source), StringComparison.OrdinalIgnoreCase)) return true;
        var target = ReadTarget(source).Target;
        return target.Length > 0 && ReadTarget(linkPath).Target.Equals(target, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns the target path and arguments of a .lnk, or the URL of a .url file. Empty when unknown.</summary>
    public static (string Target, string Arguments) ReadTarget(string path)
    {
        try
        {
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in File.ReadLines(path))
                    if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                        return (line[4..].Trim(), "");
                return ("", "");
            }
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                return (path, "");

            var link = (IShellLinkW)new CShellLink();
            try
            {
                ((IPersistFile)link).Load(path, 0);
                var sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                var target = sb.ToString();
                sb.Clear();
                link.GetArguments(sb, sb.Capacity);
                return (target, sb.ToString());
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        catch (Exception)
        {
            return ("", "");
        }
    }

    /// <summary>
    /// For a shortcut to a folder, the folder's path, even when the folder is currently missing (the
    /// shortcut remembers that its target was a folder). Null for shortcuts to files or apps.
    /// </summary>
    public static string? ReadFolderTarget(string linkPath)
    {
        const int FindDataSize = 592;   // WIN32_FIND_DATAW; dwFileAttributes is its first field
        const int FILE_ATTRIBUTE_DIRECTORY = 0x10;
        IntPtr fd = Marshal.AllocHGlobal(FindDataSize);
        try
        {
            var link = (IShellLinkW)new CShellLink();
            try
            {
                ((IPersistFile)link).Load(linkPath, 0);
                for (int i = 0; i < FindDataSize; i += 4) Marshal.WriteInt32(fd, i, 0);
                var sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, fd, 0);
                var target = sb.ToString();
                if (string.IsNullOrWhiteSpace(target)) return null;
                bool isDir = Directory.Exists(target) || (!File.Exists(target) && (Marshal.ReadInt32(fd) & FILE_ATTRIBUTE_DIRECTORY) != 0);
                return isDir ? target : null;
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        catch (Exception) { return null; }
        finally { Marshal.FreeHGlobal(fd); }
    }

    /// <summary>
    /// Where the item's icon lives (file + index), for .exe, .lnk and .url items. Null when the
    /// icon has to come from the shell instead (Store apps, documents, folders).
    /// </summary>
    public static (string File, int Index)? ReadIconLocation(string path)
    {
        try
        {
            static (string, int)? Usable(string? file, int index)
            {
                if (string.IsNullOrWhiteSpace(file)) return null;
                file = Environment.ExpandEnvironmentVariables(file.Trim('"'));
                var ext = Path.GetExtension(file).ToLowerInvariant();
                return File.Exists(file) && ext is ".exe" or ".dll" or ".ico" or ".icl" or ".cpl" or ".ocx" or ".ax" ? (file, index) : null;
            }

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".exe") return (path, 0);

            if (ext == ".url")
            {
                string? file = null;
                int index = 0;
                foreach (var line in File.ReadLines(path))
                {
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) file = line[9..];
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) int.TryParse(line[10..], out index);
                }
                return Usable(file, index);
            }

            if (ext != ".lnk") return null;
            var link = (IShellLinkW)new CShellLink();
            try
            {
                ((IPersistFile)link).Load(path, 0);
                var sb = new StringBuilder(1024);
                link.GetIconLocation(sb, sb.Capacity, out int idx);
                if (Usable(sb.ToString(), idx) is { } loc) return loc;
                sb.Clear();
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return Usable(sb.ToString(), 0);
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// For a shortcut to an app in the Apps folder (a Store app, or an app dragged out of Start), the
    /// app's ID, e.g. "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App". Null for any other shortcut.
    /// </summary>
    public static string? ReadAppId(string linkPath)
    {
        if (!linkPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var link = (IShellLinkW)new CShellLink();
            try
            {
                ((IPersistFile)link).Load(linkPath, 0);
                link.GetIDList(out var pidl);
                if (pidl == IntPtr.Zero) return null;
                IntPtr apps = IntPtr.Zero;
                try
                {
                    // Only items directly inside the Apps folder; the item's own name is then the app ID.
                    if (SHParseDisplayName("shell:AppsFolder", IntPtr.Zero, out apps, 0, out _) != 0) return null;
                    if (!ILIsParent(apps, pidl, true)) return null;
                    if (SHGetNameFromIDList(pidl, SIGDN_PARENTRELATIVEPARSING, out var name) != 0 || name == IntPtr.Zero) return null;
                    var id = Marshal.PtrToStringUni(name);
                    Marshal.FreeCoTaskMem(name);
                    return string.IsNullOrWhiteSpace(id) ? null : id;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pidl);
                    if (apps != IntPtr.Zero) Marshal.FreeCoTaskMem(apps);
                }
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// False only when Windows says the app is no longer in the Apps folder (it was uninstalled).
    /// Any other answer, including errors, counts as installed so nothing is flagged by mistake.
    /// </summary>
    public static bool AppInstalled(string appId)
    {
        int hr = SHParseDisplayName(@"shell:AppsFolder\" + appId, IntPtr.Zero, out var pidl, 0, out _);
        if (hr == 0) Marshal.FreeCoTaskMem(pidl);
        return hr != unchecked((int)0x80070002);   // HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND)
    }

    const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;
    const uint SIGDN_NORMALDISPLAY = 0;

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    [DllImport("shell32.dll")]
    static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdnName, out IntPtr ppszName);

    [DllImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ILIsParent(IntPtr pidlParent, IntPtr pidlBelow, [MarshalAs(UnmanagedType.Bool)] bool fImmediate);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class CShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
