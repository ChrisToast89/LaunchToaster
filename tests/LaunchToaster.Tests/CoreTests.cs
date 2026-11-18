using LaunchToaster.Core;

namespace LaunchToaster.Tests;

public class GridMathTests
{
    [Theory]
    [InlineData(260, 64, 4, 65)]
    [InlineData(260, 100, 2, 130)]
    [InlineData(50, 64, 1, 50)]     // narrower than one cell: still one column
    [InlineData(260, 30, 8, 32.5)]  // tiny icons: dense grid
    public void Layout_fills_the_row(double available, double min, int cols, double cell)
    {
        var (c, w) = GridMath.Layout(available, min);
        Assert.Equal(cols, c);
        Assert.Equal(cell, w, 3);
    }

    [Fact]
    public void Layout_handles_unbounded_width()
    {
        var (c, w) = GridMath.Layout(double.PositiveInfinity, 64);
        Assert.Equal(1, c);
        Assert.Equal(64, w);
    }

    [Fact]
    public void Labels_hide_below_threshold()
    {
        Assert.False(GridMath.ShowLabels(32));
        Assert.True(GridMath.ShowLabels(36));
        Assert.True(GridMath.MinCellWidth(24, false) < GridMath.MinCellWidth(48, true));
    }
}

public class CategorizerTests
{
    readonly Categorizer _c = new(Categorizer.DefaultRules());

    [Theory]
    [InlineData("Visual Studio Code", null, null, "Development")]
    [InlineData("Notepad++", null, null, "Development")]
    [InlineData("Notepad", null, null, "Utilities")]
    [InlineData("Microsoft Edge", null, null, "Internet")]
    [InlineData("LaunchToaster", null, null, "")]                 // whole-word only
    [InlineData("Blender 5.2", null, null, "Graphics")]
    [InlineData("Some Game", null, @"D:\Steam\steamapps\common\X\x.exe", "Games")]
    [InlineData("x86_x64 Cross Tools Command Prompt for VS", null, null, "Development")]
    [InlineData("Bambu Studio", null, null, "3D and Printing")]
    [InlineData("LAV Video", "MPC-HC", null, "Codecs")]
    [InlineData("Character Map", "Windows Tools", null, "Utilities")]
    [InlineData("Disk Cleanup", "Windows Tools", null, "System")]
    [InlineData("Mystery App", "Windows Accessories", null, "Utilities")]   // folder hint as fallback
    public void Categorizes(string name, string? hint, string? target, string expected) =>
        Assert.Equal(expected, _c.Categorize(name, hint, target));

    [Theory]
    [InlineData("Uninstall Foo", null, true)]
    [InlineData("Foo Readme", null, true)]
    [InlineData("Python 3.12 Module Docs (64-bit)", null, true)]
    [InlineData("Foo", @"C:\Program Files\Foo\unins000.exe", true)]
    [InlineData("Foo Website", "https://foo.example", true)]
    [InlineData("Foo", @"C:\Program Files\Foo\manual.pdf", true)]
    [InlineData("Foo", @"C:\Program Files\Foo\foo.exe", false)]
    [InlineData("Helper Tool", null, false)]
    public void Flags_junk(string name, string? target, bool junk) =>
        Assert.Equal(junk, Organizer.IsJunk(name, target));
}

public class LibraryTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "launchtoaster-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    void Touch(string rel) { var p = Path.Combine(_root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, ""); }

    [Fact]
    public void Sections_sort_pinned_first_then_saved_order_then_alpha_unsorted_last()
    {
        Touch(@"Media\VLC.lnk");
        Touch(@"Dev\Code.lnk");
        Touch(@"Zeta\Z.lnk");
        Touch(@"Loose.lnk");
        Touch(@"Dev\notes.txt");   // not an app: ignored

        var sections = Library.Load(_root, new[] { "Zeta" });
        Assert.Equal(new[] { "Pinned", "Zeta", "Dev", "Media", "Unsorted" }, sections.Select(s => s.Name));
        Assert.True(sections[^1].IsRoot);
        Assert.Single(sections.Single(s => s.Name == "Dev").Items);
    }

    [Fact]
    public void UniquePath_never_overwrites()
    {
        Touch(@"A\App.lnk");
        var dir = Path.Combine(_root, "A");
        Assert.EndsWith("App (2).lnk", Library.UniquePath(dir, "App.lnk"));
    }

    [Fact]
    public void MoveToSection_moves_and_keeps_name_unique()
    {
        Touch(@"A\App.lnk");
        Touch(@"B\App.lnk");
        var moved = Library.MoveToSection(Path.Combine(_root, @"A\App.lnk"), Path.Combine(_root, "B"));
        Assert.EndsWith(@"B\App (2).lnk", moved);
        Assert.False(File.Exists(Path.Combine(_root, @"A\App.lnk")));
    }

    [Fact]
    public void AddToSection_creates_a_working_shortcut_for_an_exe()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Tools"));
        var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        var link = Library.AddToSection(Path.Combine(_root, "Tools"), notepad);
        Assert.EndsWith("notepad.lnk", link);
        Assert.Equal(notepad, ShellLink.ReadTarget(link).Target, ignoreCase: true);
    }

    [Fact]
    public void Custom_order_puts_listed_items_first_and_keeps_the_rest_alphabetical()
    {
        Touch(@"Dev\Alpha.lnk");
        Touch(@"Dev\Bravo.lnk");
        Touch(@"Dev\Charlie.lnk");
        Touch(@"Dev\Delta.lnk");
        var s = new ShelfSettings { LibraryPath = _root };
        s.SetItemOrder("dev", new() { "Charlie.lnk", "Missing.lnk", "Alpha.lnk" });
        var dev = Library.Load(s).Single(x => x.Name == "Dev");
        Assert.Equal(new[] { "Charlie", "Alpha", "Bravo", "Delta" }, dev.Items.Select(i => i.Name));
    }

    [Fact]
    public void Renaming_a_section_carries_its_settings()
    {
        var s = new ShelfSettings();
        s.SectionOrder.Add("Dev");
        s.SetSectionIconSize("Dev", 30);
        s.SetCollapsed("Dev", true);
        s.SetItemOrder("Dev", new() { "a.lnk" });
        s.RenameSection("Dev", "Code");
        Assert.Equal("Code", s.SectionOrder[0]);
        Assert.Equal(30, s.GetSectionIconSize("Code"));
        Assert.True(s.IsCollapsed("Code"));
        Assert.Equal(new[] { "a.lnk" }, s.GetItemOrder("Code"));
        Assert.Null(s.GetSectionIconSize("Dev"));
    }

    [Fact]
    public void Broken_shortcuts_are_detected()
    {
        Directory.CreateDirectory(Path.Combine(_root, "A"));
        var gone = Path.Combine(_root, "gone.exe");
        File.WriteAllText(gone, "");
        var link = Library.AddToSection(Path.Combine(_root, "A"), gone);
        Assert.False(Library.IsBroken(link));
        File.Delete(gone);
        Assert.True(Library.IsBroken(link));
        Assert.False(Library.IsBroken(Path.Combine(_root, "not-a-shortcut.url")));
    }

    [Fact]
    public void Usage_tracks_recent_and_survives_moves()
    {
        var store = new UsageStore(Path.Combine(_root, "usage.json"));
        var a = Path.Combine(_root, @"X\A.lnk");
        var b = Path.Combine(_root, @"X\B.lnk");
        var c = Path.Combine(_root, @"X\C.lnk");
        store.RecordLaunch(a, new DateTime(2026, 1, 1));
        store.RecordLaunch(b, new DateTime(2026, 1, 3));
        store.RecordLaunch(a, new DateTime(2026, 1, 2));
        Assert.Equal(new[] { b, a }, store.Recent(new[] { a, b, c }, 5));
        Assert.Equal(2, store.CountFor(a));

        var moved = Path.Combine(_root, @"Y\A2.lnk");
        store.Rename(a, moved);
        var reloaded = new UsageStore(Path.Combine(_root, "usage.json"));
        Assert.Equal(2, reloaded.CountFor(moved));
        Assert.Equal(0, reloaded.CountFor(a));
    }

    [Fact]
    public void Settings_round_trip_and_clamp()
    {
        var path = Path.Combine(_root, "settings.json");
        var s = new ShelfSettings { Edge = DockEdge.Right, IconSize = 500, Width = 10 };
        s.SetSectionIconSize("Games", 200);   // above the 128 px cap
        s.SetSectionIconSize("Art", 96);      // a large size is kept
        s.SetGroupStyle("Dev", new GroupStyle { View = GroupView.List });
        s.Save(path);
        var back = ShelfSettings.Load(path);
        Assert.Equal(DockEdge.Right, back.Edge);
        Assert.Equal(128, ShelfSettings.MaxIconSize);
        Assert.Equal(ShelfSettings.MaxIconSize, back.IconSize);
        Assert.Equal(ShelfSettings.MinWidth, back.Width);
        Assert.Equal(128, back.GetSectionIconSize("games"));
        Assert.Equal(96, back.GetSectionIconSize("art"));
        Assert.Equal(GroupView.List, back.GetGroupStyle("dev")?.View);
    }

    [Fact]
    public void Shelf_icon_size_defaults_to_the_group_size_and_clamps_to_16()
    {
        var path = Path.Combine(_root, "s2.json");
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, """{ "IconSize": 30 }""");
        Assert.Equal(30, ShelfSettings.Load(path).ShelfIconSize);
        File.WriteAllText(path, """{ "IconSize": 30, "ShelfIconSize": 4 }""");
        Assert.Equal(16, ShelfSettings.Load(path).ShelfIconSize);
    }

    [Fact]
    public void Shortcut_to_an_uninstalled_store_style_app_is_broken()
    {
        var removed = Path.Combine(AppContext.BaseDirectory, "Fixtures", "RemovedApp.lnk");
        Assert.Equal("Greenshot", ShellLink.ReadAppId(removed));
        Assert.True(Library.IsBroken(removed));
    }

    [Fact]
    public void Shortcut_to_an_installed_store_app_is_not_broken()
    {
        Assert.False(ShellLink.AppInstalled("Bogus.NotAnApp_123!App"));

        // Use whichever of these the machine has: Windows Server build agents lack Calculator.
        var appId = new[]
        {
            "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
            "Microsoft.Windows.Explorer",
            "Microsoft.Windows.ControlPanel",
            "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
        }.FirstOrDefault(ShellLink.AppInstalled);
        if (appId == null) return;   // no Apps folder entries at all (e.g. Server Core): nothing to check

        Directory.CreateDirectory(_root);
        var link = Path.Combine(_root, "App.lnk");
        ShellLink.CreateFromParsingName(link, @"shell:AppsFolder\" + appId);
        Assert.Equal(appId, ShellLink.ReadAppId(link), ignoreCase: true);
        Assert.False(Library.IsBroken(link));
    }

    [Fact]
    public void Hover_open_is_on_by_default_and_its_delay_clamps()
    {
        var path = Path.Combine(_root, "s3.json");
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, "{}");
        var s = ShelfSettings.Load(path);
        Assert.True(s.HoverOpenGroups);
        Assert.True(s.HoverShowsButtons);
        Assert.Equal(600, s.GroupHoverMs);
        File.WriteAllText(path, """{ "HoverOpenGroups": false, "GroupHoverMs": 5 }""");
        s = ShelfSettings.Load(path);
        Assert.False(s.HoverOpenGroups);
        Assert.Equal(100, s.GroupHoverMs);
    }

    [Fact]
    public void Rename_migration_copies_settings_and_moves_the_default_library()
    {
        var oldConfig = Path.Combine(_root, @"AppData\EdgeShelf");
        var newConfig = Path.Combine(_root, @"AppData\LaunchToaster");
        var oldLib = Path.Combine(_root, @"Docs\EdgeShelf Library");
        var newLib = Path.Combine(_root, @"Docs\LaunchToaster Library");
        Touch(@"Docs\EdgeShelf Library\Dev\Code.lnk");
        new ShelfSettings { LibraryPath = oldLib, IconSize = 30 }.Save(Path.Combine(oldConfig, "settings.json"));
        Directory.CreateDirectory(Path.Combine(oldConfig, "logs"));
        File.WriteAllText(Path.Combine(oldConfig, @"logs\organize-1.json"), $"[{{\"Dest\":\"{oldLib.Replace("\\", "\\\\")}\\\\Dev\\\\Code.lnk\"}}]");

        var result = DataMigration.Run(oldConfig, newConfig, oldLib, newLib);

        Assert.NotNull(result);
        Assert.True(File.Exists(Path.Combine(newLib, @"Dev\Code.lnk")));
        Assert.False(Directory.Exists(oldLib));
        Assert.True(Directory.Exists(oldConfig));   // kept as a backup
        var migrated = ShelfSettings.Load(Path.Combine(newConfig, "settings.json"));
        Assert.Equal(newLib, migrated.LibraryPath);
        Assert.Equal(30, migrated.IconSize);
        Assert.Contains("LaunchToaster Library", File.ReadAllText(Path.Combine(newConfig, @"logs\organize-1.json")));

        // Second run: nothing to do.
        Assert.Null(DataMigration.Run(oldConfig, newConfig, oldLib, newLib));
    }

    [Fact]
    public void Rename_migration_leaves_a_custom_library_alone()
    {
        var oldConfig = Path.Combine(_root, @"A\EdgeShelf");
        var newConfig = Path.Combine(_root, @"A\LaunchToaster");
        var custom = Path.Combine(_root, @"Elsewhere\MyApps");
        Directory.CreateDirectory(custom);
        new ShelfSettings { LibraryPath = custom }.Save(Path.Combine(oldConfig, "settings.json"));
        DataMigration.Run(oldConfig, newConfig, Path.Combine(_root, @"Docs\EdgeShelf Library"), Path.Combine(_root, @"Docs\LaunchToaster Library"));
        Assert.Equal(custom, ShelfSettings.Load(Path.Combine(newConfig, "settings.json")).LibraryPath);
        Assert.True(Directory.Exists(custom));
    }

    [Fact]
    public void Group_style_with_only_a_view_is_kept()
    {
        var s = new ShelfSettings();
        s.SetGroupStyle("Media", new GroupStyle { View = GroupView.NamedIcons });
        Assert.NotNull(s.GetGroupStyle("MEDIA"));
        s.SetGroupStyle("Media", new GroupStyle());
        Assert.Null(s.GetGroupStyle("Media"));
    }
}

public class IconPackTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "launchtoaster-icons-" + Guid.NewGuid().ToString("N"));

    public IconPackTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch { } }

    string Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[] { 0 });
        return path;
    }

    [Fact]
    public void Matches_by_name_ignoring_case_spaces_and_punctuation()
    {
        var code = Touch(Path.Combine("pack", "apps", "visual-studio-code.png"));
        var firefox = Touch(Path.Combine("pack", "Firefox.ico"));
        Touch(Path.Combine("pack", "readme.txt"));
        var pack = IconPack.Load(Path.Combine(_root, "pack"));

        Assert.Equal(2, pack.Files.Count);
        Assert.Equal(code, pack.Match("Visual Studio Code"));
        Assert.Equal(firefox, pack.Match("Mozilla Firefox", "firefox"));   // falls back to the exe name
        Assert.Null(pack.Match("Notepad"));
    }

    [Fact]
    public void Prefers_ico_over_png_with_the_same_name()
    {
        Touch(Path.Combine("pack", "Steam.png"));
        var ico = Touch(Path.Combine("pack", "steam.ico"));
        Assert.Equal(ico, IconPack.Load(Path.Combine(_root, "pack")).Match("Steam"));
    }

    [Fact]
    public void Search_filters_by_normalized_name()
    {
        Touch(Path.Combine("pack", "Google Chrome.ico"));
        Touch(Path.Combine("pack", "Chromium.png"));
        Touch(Path.Combine("pack", "Edge.png"));
        var pack = IconPack.Load(Path.Combine(_root, "pack"));
        Assert.Equal(2, pack.Search("chrom").Count());
        Assert.Equal(3, pack.Search("").Count());
    }

    [Fact]
    public void Imports_a_zip_package_into_its_own_folder()
    {
        var zip = Path.Combine(_root, "Glass Icons.ip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(archive.CreateEntry("icons/Firefox.ico").Open())) w.Write("x");
            using (var w = new StreamWriter(archive.CreateEntry("theme.iptheme").Open())) w.Write("x");
        }
        var packs = Path.Combine(_root, "packs");
        var first = IconPack.Import(zip, packs);
        var second = IconPack.Import(zip, packs);
        Assert.Equal("Glass Icons", Path.GetFileName(first));
        Assert.NotEqual(first, second);
        Assert.NotNull(IconPack.Load(first).Match("firefox"));
    }

    [Fact]
    public void Import_rejects_files_that_are_not_zips()
    {
        var bogus = Touch("theme.iconpackage");
        File.WriteAllText(bogus, "not a zip");
        var packs = Path.Combine(_root, "packs");
        Assert.Throws<InvalidDataException>(() => IconPack.Import(bogus, packs));
        Assert.False(Directory.Exists(Path.Combine(packs, "theme")));   // nothing half-made left behind
    }

    [Theory]
    [InlineData(@"C:\icons\app.ico", @"C:\icons\app.ico", 0)]
    [InlineData(@"C:\Windows\System32\imageres.dll,15", @"C:\Windows\System32\imageres.dll", 15)]
    [InlineData(@"C:\a,b\icon.png", @"C:\a,b\icon.png", 0)]
    [InlineData(@"C:\x\lib.icl,-3", @"C:\x\lib.icl", -3)]
    public void Spec_parses_file_and_index(string spec, string file, int index)
    {
        Assert.Equal((file, index), IconSpec.Parse(spec));
    }

    [Fact]
    public void Spec_formats_libraries_with_an_index()
    {
        Assert.Equal(@"C:\x\app.ico", IconSpec.Format(@"C:\x\app.ico"));
        Assert.Equal(@"C:\x\shell32.dll,0", IconSpec.Format(@"C:\x\shell32.dll"));
        Assert.Equal(@"C:\x\shell32.dll,4", IconSpec.Format(@"C:\x\shell32.dll", 4));
    }

    [Fact]
    public void Chosen_app_icons_survive_a_round_trip_and_a_rename()
    {
        var path = Path.Combine(_root, "settings.json");
        var s = new ShelfSettings();
        s.SetAppIcon("Code.lnk", @"C:\icons\code.png");
        s.IconPacks.Add(@"C:\icons");
        s.Save(path);

        var loaded = ShelfSettings.Load(path);
        Assert.Equal(@"C:\icons\code.png", loaded.GetAppIcon("CODE.LNK"));
        Assert.Single(loaded.IconPacks);

        loaded.RenameAppIcon("code.lnk", "VS Code.lnk");
        Assert.Null(loaded.GetAppIcon("Code.lnk"));
        Assert.Equal(@"C:\icons\code.png", loaded.GetAppIcon("VS Code.lnk"));
        loaded.SetAppIcon("VS Code.lnk", null);
        Assert.Empty(loaded.AppIcons);
    }
}

public class FolderBrowserTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "launchtoaster-folders-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    string MakeFile(string name, int bytes, DateTime modified)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetLastWriteTime(path, modified);
        return path;
    }

    [Fact]
    public void Folders_come_first_and_names_sort_naturally()
    {
        var t = new DateTime(2026, 1, 1);
        MakeFile("Shot 10.png", 10, t);
        MakeFile("Shot 2.png", 20, t);
        MakeFile("notes.txt", 5, t);
        Directory.CreateDirectory(Path.Combine(_root, "Zeta"));
        var (entries, total) = FolderBrowser.Read(_root, FolderSort.Default);
        Assert.Equal(4, total);
        Assert.Equal(new[] { "Zeta", "notes.txt", "Shot 2.png", "Shot 10.png" }, entries.Select(e => e.Name));

        // Reversed: folders still first.
        var (desc, _) = FolderBrowser.Read(_root, new FolderSort(FolderSortKey.Name, true));
        Assert.Equal(new[] { "Zeta", "Shot 10.png", "Shot 2.png", "notes.txt" }, desc.Select(e => e.Name));
    }

    [Fact]
    public void Sorts_by_size_type_and_date_and_caps_the_list()
    {
        MakeFile("a.png", 300, new DateTime(2026, 3, 1));
        MakeFile("b.txt", 100, new DateTime(2026, 1, 1));
        MakeFile("c.jpg", 200, new DateTime(2026, 2, 1));
        Assert.Equal(new[] { "a.png", "c.jpg", "b.txt" }, FolderBrowser.Read(_root, new FolderSort(FolderSortKey.Size, true)).Entries.Select(e => e.Name));
        Assert.Equal(new[] { "c.jpg", "a.png", "b.txt" }, FolderBrowser.Read(_root, new FolderSort(FolderSortKey.Type)).Entries.Select(e => e.Name));
        Assert.Equal(new[] { "b.txt", "c.jpg", "a.png" }, FolderBrowser.Read(_root, new FolderSort(FolderSortKey.Date)).Entries.Select(e => e.Name));
        var (two, total) = FolderBrowser.Read(_root, new FolderSort(FolderSortKey.Date, true), max: 2);
        Assert.Equal(3, total);
        Assert.Equal(new[] { "a.png", "c.jpg" }, two.Select(e => e.Name));
    }

    [Fact]
    public void Toggle_reverses_the_current_column_and_starts_others_naturally()
    {
        var name = FolderSort.Default;
        Assert.True(name.Toggle(FolderSortKey.Name).Descending);
        Assert.Equal(new FolderSort(FolderSortKey.Date, true), name.Toggle(FolderSortKey.Date));
        Assert.Equal(new FolderSort(FolderSortKey.Type, false), name.Toggle(FolderSortKey.Type));
    }

    [Fact]
    public void Hidden_files_are_skipped_and_shortcuts_lose_their_extension()
    {
        var hidden = MakeFile("secret.txt", 1, DateTime.Now);
        File.SetAttributes(hidden, FileAttributes.Hidden);
        ShellLink.Create(Path.Combine(_root, "Notepad.lnk"), @"C:\Windows\notepad.exe");
        Assert.Equal(new[] { "Notepad" }, FolderBrowser.Read(_root, FolderSort.Default).Entries.Select(e => e.Name));
    }

    [Fact]
    public void A_folder_link_opens_as_a_folder_even_when_the_folder_is_missing()
    {
        var target = Path.Combine(_root, "Screens");
        Directory.CreateDirectory(target);
        var link = Path.Combine(_root, "Screens.lnk");
        ShellLink.Create(link, target);
        var appLink = Path.Combine(_root, "Notepad.lnk");
        ShellLink.Create(appLink, @"C:\Windows\notepad.exe");

        Assert.Equal(target, FolderBrowser.FolderOf(link), ignoreCase: true);
        Assert.Equal(target, FolderBrowser.FolderOf(target));
        Assert.Null(FolderBrowser.FolderOf(appLink));

        Directory.Delete(target);
        Assert.Equal(target, FolderBrowser.FolderOf(link), ignoreCase: true);
    }

    [Fact]
    public void Groups_list_their_sub_folders_and_sub_folders_move_between_groups()
    {
        var lib = Path.Combine(_root, "lib");
        Directory.CreateDirectory(Path.Combine(lib, "Work", "Scratch"));
        Directory.CreateDirectory(Path.Combine(lib, "Work", ".hidden"));
        Directory.CreateDirectory(Path.Combine(lib, "Home"));
        File.WriteAllText(Path.Combine(lib, "Work", "Scratch", "notes.txt"), "x");
        var settings = new ShelfSettings { LibraryPath = lib };
        var work = Library.Load(settings).Single(s => s.Name == "Work");
        var scratch = Assert.Single(work.Items);
        Assert.Equal("Scratch", scratch.Name);

        var moved = Library.MoveToSection(scratch.Path, Path.Combine(lib, "Home"));
        Assert.True(File.Exists(Path.Combine(moved, "notes.txt")));
        Assert.False(Directory.Exists(scratch.Path));
    }

    [Fact]
    public void Folder_sorts_save_by_path_ignoring_case()
    {
        var path = Path.Combine(_root, "s.json");
        var s = new ShelfSettings();
        s.SetFolderSort(@"D:\Pictures\Screenshots\", new FolderSort(FolderSortKey.Date, true));
        s.FolderIconSize = 20;
        s.Save(path);
        var back = ShelfSettings.Load(path);
        Assert.Equal(new FolderSort(FolderSortKey.Date, true), back.GetFolderSort(@"d:\pictures\screenshots"));
        Assert.Equal(FolderSort.Default, back.GetFolderSort(@"D:\Other"));
        Assert.Equal(20, back.FolderIconSize);
        back.SetFolderSort(@"D:\Pictures\Screenshots", FolderSort.Default);
        Assert.Empty(back.FolderSorts);
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(10, "1 KB")]
    [InlineData(1536, "2 KB")]
    [InlineData(3_565_158, "3.4 MB")]
    public void Sizes_read_like_explorer(long bytes, string expected) => Assert.Equal(expected, FolderBrowser.FormatSize(bytes));
}

public class DesktopGroupTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "launchtoaster-desktop-" + Guid.NewGuid().ToString("N"));
    string Lib => Path.Combine(_root, "lib");
    string Desk => Path.Combine(_root, "desk");
    string Public => Path.Combine(_root, "public");
    static readonly string UrlFile = string.Join(Environment.NewLine, "[InternetShortcut]", "URL=https://example.com", "");

    public DesktopGroupTests()
    {
        Directory.CreateDirectory(Path.Combine(Lib, "Work"));
        File.WriteAllText(Path.Combine(Lib, "Work", "Tool.url"), UrlFile);
        File.WriteAllText(Path.Combine(Lib, "Loose.url"), UrlFile);
        Directory.CreateDirectory(Path.Combine(Desk, "Screenshots"));
        File.WriteAllText(Path.Combine(Desk, "notes.txt"), "x");
        File.WriteAllText(Path.Combine(Desk, "Game.url"), UrlFile);
        var ini = Path.Combine(Desk, "desktop.ini");
        File.WriteAllText(ini, "");
        File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
        Directory.CreateDirectory(Public);
        File.WriteAllText(Path.Combine(Public, "Shared.url"), UrlFile);
    }

    public void Dispose()
    {
        try { File.SetAttributes(Path.Combine(Desk, "desktop.ini"), FileAttributes.Normal); } catch { }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void Desktop_group_replaces_unsorted_and_shows_everything_on_the_desktop()
    {
        var sections = Library.Load(Lib, new List<string>(), new[] { Desk, Public });
        Assert.DoesNotContain(sections, s => s.IsRoot);
        var desktop = Assert.Single(sections, s => s.IsDesktop);
        Assert.Equal("Desktop", desktop.Name);
        Assert.Equal(Desk, desktop.Path);
        // Folders, any file type (with its extension), shortcuts without theirs, the shared desktop, and the library's loose files.
        Assert.Equal(new[] { "Game", "Loose", "notes.txt", "Screenshots", "Shared" }, desktop.Items.Select(i => i.Name));
        Assert.Contains(Public, desktop.ExtraFolders);
        Assert.Contains(Lib, desktop.ExtraFolders);
        // After the ordinary groups.
        Assert.True(sections.IndexOf(desktop) > sections.FindIndex(s => s.Name == "Work"));
        Assert.Equal(Path.Combine(Desk, "Screenshots"), FolderBrowser.FolderOf(desktop.Items.Single(i => i.Name == "Screenshots").Path));
    }

    [Fact]
    public void System_icons_turned_on_in_Windows_come_first_in_the_desktop_group()
    {
        // This PC turned on, Network turned off, the rest never changed (so only the Recycle Bin shows by default).
        var shown = DesktopShellItems.Shown(c => c switch { DesktopShellItems.ThisPc => 0, DesktopShellItems.Network => 1, _ => null });
        Assert.Equal(new[] { "This PC", "Recycle Bin" }, shown.Select(i => i.Name));
        Assert.All(shown, i => Assert.True(DesktopShellItems.IsShellPath(i.Path)));
        Assert.Equal("::" + DesktopShellItems.ThisPc, shown[0].Path);

        var desktop = Library.Load(Lib, new List<string>(), new[] { Desk }, shown).Single(s => s.IsDesktop);
        Assert.Equal(new[] { "This PC", "Recycle Bin", "Game", "Loose", "notes.txt", "Screenshots" }, desktop.Items.Select(i => i.Name));
        // Not files: never a sub-folder, never reported missing.
        Assert.Null(FolderBrowser.FolderOf(shown[0].Path));
        Assert.False(Library.IsBroken(shown[0].Path));
        Assert.False(DesktopShellItems.IsShellPath(Path.Combine(Desk, "notes.txt")));
    }

    [Fact]
    public void Pinning_This_PC_makes_a_shortcut_to_it()
    {
        var pinned = Path.Combine(Lib, Library.PinnedName);
        Directory.CreateDirectory(pinned);
        var link = Library.AddToSection(pinned, DesktopShellItems.PathOf(DesktopShellItems.ThisPc));
        Assert.Equal("This PC.lnk", Path.GetFileName(link));
        Assert.True(File.Exists(link));
    }

    [Fact]
    public void Without_the_desktop_group_loose_files_are_unsorted()
    {
        var sections = Library.Load(Lib, new List<string>());
        Assert.DoesNotContain(sections, s => s.IsDesktop);
        Assert.Equal("Loose", Assert.Single(Assert.Single(sections, s => s.IsRoot).Items).Name);
    }

    [Fact]
    public void A_library_group_called_desktop_keeps_its_name()
    {
        Directory.CreateDirectory(Path.Combine(Lib, "Desktop"));
        var sections = Library.Load(Lib, new List<string>(), new[] { Desk });
        Assert.Single(sections, s => s.Name == "Desktop" && !s.IsDesktop);
        Assert.Equal("Windows desktop", Assert.Single(sections, s => s.IsDesktop).Name);
    }

    [Fact]
    public void Settings_can_turn_the_desktop_group_off_and_point_it_elsewhere()
    {
        var settings = new ShelfSettings { LibraryPath = Lib, DesktopFoldersOverride = new[] { Desk } };
        Assert.Contains(Library.Load(settings), s => s.IsDesktop && s.Path == Desk);
        settings.ShowDesktopGroup = false;
        Assert.DoesNotContain(Library.Load(settings), s => s.IsDesktop);
    }
}
