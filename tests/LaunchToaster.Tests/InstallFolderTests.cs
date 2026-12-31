using LaunchToaster.Core;

namespace LaunchToaster.Tests;

/// <summary>Which folders --install may use (uninstall removes them), and duplicate checks for picked apps.</summary>
public class InstallFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "lt-install-" + Guid.NewGuid().ToString("N"));
    static readonly HashSet<string> Build = new(StringComparer.OrdinalIgnoreCase) { "LaunchToaster.exe", "LaunchToaster.dll", @"de\LaunchToaster.resources.dll" };
    const string WindowsFolderId = "{F38BF404-1D43-42F2-9305-67DE0B28FC23}";   // FOLDERID_Windows

    public InstallFolderTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    string Folder(params string[] files)
    {
        var dir = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        foreach (var f in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f))!);
            File.WriteAllText(Path.Combine(dir, f), "x");
        }
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void New_empty_and_earlier_install_folders_are_accepted()
    {
        Assert.Null(InstallFolder.Unsafe(Path.Combine(_root, "new"), Build, "x"));
        Assert.Null(InstallFolder.Unsafe(Folder(), Build, "x"));
        Assert.Null(InstallFolder.Unsafe(Folder("install.json", "Other.txt"), Build, "x"));
    }

    [Fact]
    public void A_half_finished_install_can_be_retried() =>
        Assert.Null(InstallFolder.Unsafe(Folder("LaunchToaster.exe", @"de\LaunchToaster.resources.dll"), Build, "x"));

    [Fact]
    public void A_setup_exe_install_can_be_updated() =>
        Assert.Null(InstallFolder.Unsafe(Folder("LaunchToaster.exe", "LaunchToaster.dll", "unins000.exe", "unins000.dat"), Build, "x"));

    [Fact]
    public void A_folder_with_other_files_is_refused()
    {
        var why = InstallFolder.Unsafe(Folder("LaunchToaster.exe", @"Tools\other.exe"), Build, "x");
        Assert.NotNull(why);
        Assert.Contains(@"Tools\other.exe", why);
    }

    [Fact]
    public void Drive_roots_and_personal_folders_are_protected()
    {
        Assert.True(InstallFolder.IsProtected(@"C:\"));
        Assert.True(InstallFolder.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
        Assert.True(InstallFolder.IsProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")));
        Assert.False(InstallFolder.IsProtected(Path.Combine(_root, "LaunchToaster")));
        Assert.NotNull(InstallFolder.Unsafe(@"C:\", Build, "x"));
    }

    [Fact]
    public void An_in_place_folder_is_only_claimed_when_it_holds_just_the_build()
    {
        var clean = Folder("LaunchToaster.exe", "LaunchToaster.dll");
        File.WriteAllLines(Path.Combine(clean, InstallFolder.Manifest), new[] { "LaunchToaster.exe", "LaunchToaster.dll", InstallFolder.Manifest });
        var build = InstallFolder.BuildFiles(clean, listIfNoManifest: false)!;
        Assert.Empty(InstallFolder.Foreign(clean, build));

        File.WriteAllText(Path.Combine(clean, "someone-elses.exe"), "x");
        Assert.Equal(new[] { "someone-elses.exe" }, InstallFolder.Foreign(clean, build));

        // No manifest (a development build): nothing to compare with, so in place it's never claimed.
        Assert.Null(InstallFolder.BuildFiles(Folder("LaunchToaster.exe"), listIfNoManifest: false));
    }

    [Theory]
    [InlineData("Vendor Website", "https://example.com/")]
    [InlineData("Read Me", WindowsFolderId + @"\Vendor\readme.txt")]
    [InlineData("Remove Vendor App", @"C:\Program Files\Vendor\unins000.exe")]
    public void Start_entries_that_are_not_apps_are_junk_by_their_ID(string name, string id) =>
        Assert.True(Organizer.IsJunk(name, id));

    [Fact]
    public void A_desktop_app_is_not_junk_by_its_ID() =>
        Assert.False(Organizer.IsJunk("Notepad", WindowsFolderId + @"\notepad.exe"));

    [Fact]
    public void A_known_folder_app_ID_resolves_to_its_file()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(Path.Combine(windows, "notepad.exe"), ShellLink.AppIdFilePath(WindowsFolderId + @"\notepad.exe"), ignoreCase: true);
        Assert.Equal(@"C:\Tools\app.exe", ShellLink.AppIdFilePath(@"C:\Tools\app.exe"));
        Assert.Null(ShellLink.AppIdFilePath("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"));
    }

    [Fact]
    public void An_app_already_pinned_as_a_file_shortcut_counts_as_pinned()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var link = Path.Combine(_root, "My editor.lnk");
        ShellLink.Create(link, Path.Combine(windows, "notepad.exe"));

        Assert.True(ShellLink.PointsAtSameApp(link, ShellDrop.AppsFolderPrefix + WindowsFolderId + @"\notepad.exe"));
        Assert.False(ShellLink.PointsAtSameApp(link, ShellDrop.AppsFolderPrefix + WindowsFolderId + @"\regedit.exe"));
    }
}
