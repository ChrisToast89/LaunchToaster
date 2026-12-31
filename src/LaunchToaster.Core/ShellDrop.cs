using System.Runtime.InteropServices;

namespace LaunchToaster.Core;

/// <summary>
/// Reads the shell's "Shell IDList Array" (a CIDA), the form a drag takes when what's being dragged
/// has no file of its own. Apps dragged out of Start or the Apps folder, Store apps and This PC
/// arrive this way, with no file list.
/// </summary>
public static class ShellDrop
{
    /// <summary>The clipboard format name (CFSTR_SHELLIDLIST).</summary>
    public const string IdListFormat = "Shell IDList Array";

    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    const int MaxItems = 1000;

    /// <summary>
    /// The dropped items as something <see cref="Library.AddToSection"/> takes: a file or folder
    /// path when the item is one, <c>shell:AppsFolder\{app ID}</c> for an app, or a <c>::{CLSID}</c>
    /// parsing name for a system item like This PC. Items of any other kind are left out.
    /// </summary>
    /// <remarks>The bytes come from another program, so every offset and ID list is checked to lie inside them before the shell sees it.</remarks>
    public static List<string> Paths(byte[] cida)
    {
        var result = new List<string>();
        if (cida.Length < 12) return result;
        uint count = BitConverter.ToUInt32(cida, 0);
        if (count == 0 || count > MaxItems || cida.Length < 4 + 4 * (count + 1)) return result;

        var offsets = new int[count + 1];
        for (int i = 0; i <= count; i++)
        {
            uint off = BitConverter.ToUInt32(cida, 4 + 4 * i);
            if (off >= cida.Length || !IsIdList(cida, (int)off)) return result;
            offsets[i] = (int)off;
        }

        var mem = Marshal.AllocHGlobal(cida.Length);
        IntPtr apps = IntPtr.Zero;
        try
        {
            Marshal.Copy(cida, 0, mem, cida.Length);
            if (SHParseDisplayName("shell:AppsFolder", IntPtr.Zero, out apps, 0, out _) != 0) apps = IntPtr.Zero;
            for (int i = 1; i <= count; i++)
            {
                var full = ILCombine(mem + offsets[0], mem + offsets[i]);
                if (full == IntPtr.Zero) continue;
                try
                {
                    if (PathOf(full, apps) is { } path) result.Add(path);
                }
                finally { ILFree(full); }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
            if (apps != IntPtr.Zero) ILFree(apps);
        }
        return result;
    }

    /// <summary>True if a well-formed ID list (item IDs ending in a zero-length one) starts at the offset and fits in the buffer.</summary>
    static bool IsIdList(byte[] buffer, int offset)
    {
        for (int items = 0; items < 512; items++)
        {
            if (offset < 0 || offset + 2 > buffer.Length) return false;
            int size = BitConverter.ToUInt16(buffer, offset);
            if (size == 0) return true;
            if (size < 2 || offset + size > buffer.Length) return false;
            offset += size;
        }
        return false;
    }

    static string? PathOf(IntPtr pidl, IntPtr appsFolder)
    {
        if (Name(pidl, SIGDN_FILESYSPATH) is { Length: > 0 } file) return file;
        if (appsFolder != IntPtr.Zero && ILIsParent(appsFolder, pidl, true)
            && Name(pidl, SIGDN_PARENTRELATIVEPARSING) is { Length: > 0 } appId)
            return AppsFolderPrefix + appId;
        if (Name(pidl, SIGDN_DESKTOPABSOLUTEPARSING) is { } parsing && DesktopShellItems.IsShellPath(parsing))
            return parsing;
        return null;
    }

    static string? Name(IntPtr pidl, uint sigdn)
    {
        if (SHGetNameFromIDList(pidl, sigdn, out var name) != 0 || name == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(name); }
        finally { Marshal.FreeCoTaskMem(name); }
    }

    const uint SIGDN_FILESYSPATH = 0x80058000;
    const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;
    const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;

    [DllImport("shell32.dll")]
    static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdnName, out IntPtr ppszName);

    [DllImport("shell32.dll")]
    static extern IntPtr ILCombine(IntPtr pidl1, IntPtr pidl2);

    [DllImport("shell32.dll")]
    static extern void ILFree(IntPtr pidl);

    [DllImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ILIsParent(IntPtr pidlParent, IntPtr pidlBelow, [MarshalAs(UnmanagedType.Bool)] bool fImmediate);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);
}
