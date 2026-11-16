using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using LaunchToaster.Core;

namespace LaunchToaster;

/// <summary>
/// Pick the icon an app shows on the shelf: from an icon pack, any .ico/.png file, or an icon inside
/// a program or library (the app's own file, or Windows' icon libraries). Nothing about the app or
/// its shortcut changes; the choice is a LaunchToaster setting.
/// </summary>
static class AppIconPicker
{
    const int MaxShown = 800;
    const int Thumb = 40;

    public sealed record Result(string? Spec);

    /// <param name="current">The icon chosen now, or null for the app's own.</param>
    /// <returns>Null if cancelled; otherwise the new choice (Spec null = use the app's own icon).</returns>
    /// <param name="show">Shows the window (default: as a dialog); render mode substitutes its own.</param>
    public static Result? Ask(Window? owner, string appName, string shortcutPath, string? current, Func<Window, bool?>? show = null)
    {
        string? chosen = current;
        Result? result = null;
        // What shows with nothing chosen: a matching icon-pack icon, else the app's own.
        var automatic = IconSources.Matching ? IconSources.PackMatch(shortcutPath) : null;

        var preview = new Image { Width = 64, Height = 64, Margin = new Thickness(0, 0, 14, 0) };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        var source = new TextBlock { Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
        void ShowChosen()
        {
            if (chosen != null)
            {
                preview.Source = IconLoader.FromSpec(chosen, 128);
                source.Text = Describe(chosen);
            }
            else if (automatic != null)
            {
                preview.Source = IconLoader.FromSpec(automatic, 128);
                source.Text = $"Automatic: {Describe(automatic)}";
            }
            else
            {
                preview.Source = OwnIcon(shortcutPath);
                source.Text = "Its own icon";
            }
        }

        var grid = new WrapPanel { Width = 10 * (Thumb + 14) };
        var hint = new TextBlock { Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 2, 6), MaxWidth = grid.Width };
        var gridHost = new StackPanel();
        gridHost.Children.Add(hint);
        gridHost.Children.Add(grid);
        var scroller = new ScrollViewer { Content = gridHost, Height = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) };
        int generation = 0;

        void Show(IEnumerable<string> specs, string emptyText, string? note = null)
        {
            int gen = ++generation;
            grid.Children.Clear();
            var list = specs.Take(MaxShown + 1).ToList();
            bool more = list.Count > MaxShown;
            if (more) list.RemoveAt(list.Count - 1);
            hint.Text = list.Count == 0 ? emptyText : more ? $"Showing the first {MaxShown}. Search to narrow it down." : note ?? "";
            hint.Visibility = hint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var spec in list)
            {
                var s = spec;
                var img = new Image { Width = Thumb, Height = Thumb };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var b = new ToggleButton
                {
                    Content = img, Width = Thumb + 12, Height = Thumb + 12, Margin = new Thickness(1),
                    Padding = new Thickness(0), IsChecked = string.Equals(s, chosen, StringComparison.OrdinalIgnoreCase),
                    ToolTip = Describe(s),
                };
                System.Windows.Automation.AutomationProperties.SetName(b, Describe(s));
                b.Click += (_, _) =>
                {
                    chosen = s;
                    foreach (var other in grid.Children.OfType<ToggleButton>()) other.IsChecked = other == b;
                    ShowChosen();
                };
                grid.Children.Add(b);
                // Thumbnails fill in after the window appears, so big libraries don't stall it.
                b.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    if (gen == generation) img.Source = IconLoader.FromSpec(s, 48);
                });
            }
            scroller.ScrollToTop();
        }

        void ShowLibrary(string file)
        {
            int count = IconLoader.IconCount(file);
            Show(Enumerable.Range(0, Math.Max(0, count)).Select(i => IconSpec.Format(file, i)),
                $"{Path.GetFileName(file)} has no icons.", $"{count} icon{(count == 1 ? "" : "s")} in {Path.GetFileName(file)}");
        }

        var packs = IconSources.Packs;
        var search = new TextBox { ToolTip = "Search your icon packs by name" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search icon packs");
        void SearchPacks()
        {
            if (packs.Count == 0)
            {
                Show(Array.Empty<string>(), "No icon packs yet. Add a folder of icons, or import a Stardock IconPackager (.ip) or .zip package, under Settings > Icon packs. Or use the buttons above.");
                return;
            }
            var q = search.Text.Trim();
            var found = packs.SelectMany(p => p.Search(q)).ToList();
            // .icl libraries in a pack expand into their icons.
            var specs = found.SelectMany(f => Path.GetExtension(f).Equals(".icl", StringComparison.OrdinalIgnoreCase)
                ? Enumerable.Range(0, IconLoader.IconCount(f)).Select(i => IconSpec.Format(f, i))
                : new[] { f });
            Show(specs, q.Length > 0 ? $"No icons named like “{q}” in your icon packs." : "Your icon packs are empty.");
        }
        var searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); SearchPacks(); };
        search.TextChanged += (_, _) => { searchTimer.Stop(); searchTimer.Start(); };

        var (target, _) = SafeTarget(shortcutPath);
        var packsButton = new Button { Content = "Icon packs", Margin = new Thickness(0, 0, 6, 0) };
        packsButton.Click += (_, _) => SearchPacks();
        var appButton = new Button { Content = "From the app", Margin = new Thickness(0, 0, 6, 0), IsEnabled = target != null && IconSpec.IsLibrary(target), ToolTip = "Every icon inside the app's program file" };
        appButton.Click += (_, _) => { if (target != null) ShowLibrary(target); };
        var windowsButton = new Button { Content = "Windows icons", Margin = new Thickness(0, 0, 6, 0), ToolTip = "Icons that come with Windows (imageres.dll, shell32.dll)" };
        windowsButton.Click += (_, _) =>
        {
            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var files = new[] { "imageres.dll", "shell32.dll", "ddores.dll", "mmres.dll" }.Select(f => Path.Combine(sys, f)).Where(File.Exists);
            Show(files.SelectMany(f => Enumerable.Range(0, IconLoader.IconCount(f)).Select(i => IconSpec.Format(f, i))), "Couldn't read the Windows icon libraries.");
        };
        var browseButton = new Button { Content = "Browse…" };

        var sources = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        sources.Children.Add(packsButton);
        sources.Children.Add(appButton);
        sources.Children.Add(windowsButton);
        sources.Children.Add(browseButton);

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        var reset = new Button
        {
            Content = automatic != null ? "Automatic" : "Use its own icon", MinWidth = 84,
            ToolTip = automatic != null ? "Use the icon pack's match for this app. Its own icon is under \"From the app\"." : "Go back to the app's own icon",
        };
        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        DockPanel.SetDock(reset, Dock.Left);
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(reset);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text = appName, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left });
        title.Children.Add(source);
        var header = new DockPanel();
        header.Children.Add(preview);
        header.Children.Add(title);

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(header);
        root.Children.Add(sources);
        var searchRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = packs.Count > 0 ? Visibility.Visible : Visibility.Collapsed };
        var searchLabel = new TextBlock { Text = "Search packs", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(searchLabel, Dock.Left);
        searchRow.Children.Add(searchLabel);
        searchRow.Children.Add(search);
        root.Children.Add(searchRow);
        root.Children.Add(scroller);
        root.Children.Add(buttons);

        var win = new Window
        {
            Title = $"Icon for {appName}",
            Content = root,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 13,
        };
        if (owner is { IsVisible: true }) win.Owner = owner;

        browseButton.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Choose an icon for {appName}",
                Filter = "Icons and images|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.icl;*.exe;*.dll|Icon files (*.ico, *.icl)|*.ico;*.icl|Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Programs and libraries|*.exe;*.dll;*.icl|All files|*.*",
            };
            if (dlg.ShowDialog(win) != true) return;
            var file = dlg.FileName;
            if (IconSpec.IsLibrary(file) && IconLoader.IconCount(file) > 1) { ShowLibrary(file); return; }
            var spec = IconSpec.Format(file);
            if (IconLoader.FromSpec(spec, 48) == null) { MessageBox.Show(win, $"{Path.GetFileName(file)} doesn't contain an icon LaunchToaster can show.", "LaunchToaster"); return; }
            chosen = spec;
            Show(new[] { spec }, "");
            ShowChosen();
        };
        ok.Click += (_, _) => { result = new Result(chosen); win.DialogResult = true; };
        reset.Click += (_, _) => { result = new Result(null); win.DialogResult = true; };

        ShowChosen();
        win.Loaded += (_, _) =>
        {
            // Start where an answer is most likely: pack icons named like the app, else the app's own file.
            if (packs.Count > 0) { search.Text = appName; SearchPacks(); if (grid.Children.Count == 0) { search.Text = ""; SearchPacks(); } }
            else if (appButton.IsEnabled && IconLoader.IconCount(target!) > 1) ShowLibrary(target!);
            else SearchPacks();
            search.Focus();
        };
        (show ?? (w => w.ShowDialog()))(win);
        return result;
    }

    static (string? Target, string Args) SafeTarget(string shortcutPath)
    {
        try
        {
            var (t, a) = ShellLink.ReadTarget(shortcutPath);
            return (string.IsNullOrEmpty(t) || !File.Exists(t) ? null : t, a);
        }
        catch { return (null, ""); }
    }

    static ImageSource? OwnIcon(string shortcutPath) => IconLoader.LoadOwn(shortcutPath);

    static string Describe(string spec)
    {
        var (file, index) = IconSpec.Parse(spec);
        var pack = IconSources.Packs.FirstOrDefault(p => file.StartsWith(p.Folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        var name = Path.GetFileName(file);
        var where = pack != null ? $"{name} from the {pack.Name} icon pack" : name;
        return IconSpec.IsLibrary(file) || index != 0 ? $"{where}, icon {index + 1}" : where;
    }
}
