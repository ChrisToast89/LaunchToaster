using System.Runtime.InteropServices;
using LaunchToaster.Core;

namespace LaunchToaster.Tests;

/// <summary>Drops of shell items with no file: apps from the Apps folder, This PC.</summary>
public class ShellDropTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "lt-drop-" + Guid.NewGuid().ToString("N"));

    public ShellDropTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    [Fact]
    public void Folders_and_system_items_dropped_from_the_desktop_are_read()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var cida = Cida(new byte[2], Pidl(windows), Pidl("::" + DesktopShellItems.ThisPc));
        var paths = ShellDrop.Paths(cida);
        Assert.Equal(2, paths.Count);
        Assert.Equal(windows, paths[0], ignoreCase: true);
        Assert.Equal(DesktopShellItems.PathOf(DesktopShellItems.ThisPc), paths[1], ignoreCase: true);
    }

    [Fact]
    public void An_app_dropped_from_the_Apps_folder_becomes_a_shortcut_to_it()
    {
        var apps = OnSta(AppsFolder.EnumerateAll);
        if (apps.Count == 0) return;   // a Windows without an Apps folder (some server installs)
        var (name, id) = apps[0];

        var parent = Pidl("shell:AppsFolder");
        var full = Pidl(ShellDrop.AppsFolderPrefix + id);
        var child = full[(parent.Length - 2)..];   // the app's own ID, relative to the Apps folder
        var paths = ShellDrop.Paths(Cida(parent, child));
        Assert.Equal(new[] { ShellDrop.AppsFolderPrefix + id }, paths);

        var link = Library.AddToSection(_root, paths[0]);
        Assert.Equal(Library.SafeFileName(name) + ".lnk", Path.GetFileName(link));
        Assert.Equal(id, ShellLink.ReadAppId(link), ignoreCase: true);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 1, 0, 0, 0, 12, 0, 0, 0, 200, 0, 0, 0 })]                   // offsets past the end
    [InlineData(new byte[] { 1, 0, 0, 0, 12, 0, 0, 0, 12, 0, 0, 0, 40, 0, 1, 2 })]       // an ID list that runs off the end
    [InlineData(new byte[] { 255, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0 })]             // absurd count
    public void Malformed_drops_are_ignored(byte[] cida) => Assert.Empty(ShellDrop.Paths(cida));

    // ---------- helpers: build a CIDA the way the shell does ----------

    static byte[] Cida(byte[] parent, params byte[][] children)
    {
        var lists = new[] { parent }.Concat(children).ToArray();
        int header = 4 + 4 * lists.Length;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((uint)children.Length);
        int offset = header;
        foreach (var l in lists) { w.Write((uint)offset); offset += l.Length; }
        foreach (var l in lists) w.Write(l);
        return ms.ToArray();
    }

    /// <summary>The absolute ID list for a parsing name, as bytes (with its two-byte terminator).</summary>
    static byte[] Pidl(string parsingName)
    {
        Marshal.ThrowExceptionForHR(SHParseDisplayName(parsingName, IntPtr.Zero, out var pidl, 0, out _));
        try
        {
            var bytes = new byte[ILGetSize(pidl)];
            Marshal.Copy(pidl, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var t = new Thread(() => { try { result = work(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
        return result;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    static extern uint ILGetSize(IntPtr pidl);
}
