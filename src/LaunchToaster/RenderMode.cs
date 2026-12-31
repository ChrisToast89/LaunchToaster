using System;
using System.IO;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LaunchToaster.Core;
using GroupStyle = LaunchToaster.Core.GroupStyle;

namespace LaunchToaster;

/// <summary>
/// Off-screen render of the shelf to a PNG, for checking layout without opening a window:
///   LaunchToaster.exe --render out.png [--library DIR] [--width 280] [--height 900] [--icon 44]
///                 [--theme light|dark] [--search TEXT] [--scale 1.5]
/// Settings are never saved in this mode.
/// </summary>
static class RenderMode
{
    public static void Run(string[] args)
    {
        string? Opt(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        double Num(string name, double fallback) => double.TryParse(Opt(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

        var output = Path.GetFullPath(Opt("--render") ?? "shelf.png");
        double width = Num("--width", 280), height = Num("--height", 900), scale = Num("--scale", 1.5);

        var settings = ShelfSettings.Load();
        if (Opt("--library") is string lib) settings.LibraryPath = Path.GetFullPath(lib);
        if (Opt("--icon-pack") is string iconPack) settings.IconPacks = new() { Path.GetFullPath(iconPack) };
        // Never show the real desktop in a render unless asked: --desktop <folder> uses a stand-in, --desktop none hides it.
        var desktopOpt = Opt("--desktop");
        if (desktopOpt == "none") settings.ShowDesktopGroup = false;
        else if (desktopOpt == "real") settings.ShowDesktopGroup = true;
        else if (desktopOpt != null)
        {
            // A stand-in desktop shows This PC and the Recycle Bin, whatever this PC has turned on.
            settings.ShowDesktopGroup = true;
            settings.DesktopFoldersOverride = new[] { Path.GetFullPath(desktopOpt) };
            settings.DesktopShellItemsOverride = DesktopShellItems.Shown(c => c is DesktopShellItems.ThisPc or DesktopShellItems.RecycleBin ? 0 : 1);
        }
        else settings.ShowDesktopGroup = false;
        if (Opt("--icon") is not null) settings.IconSize = ShelfSettings.ClampIcon(Num("--icon", 44));
        settings.CollapsedSections.Clear();
        settings.SectionIconSizes.Clear();

        var theme = Opt("--theme");
        if (Opt("--background") is string bg && Enum.TryParse<PanelBackground>(bg, true, out var pb)) settings.Background = pb;
        if (args.Contains("--names")) settings.ShowNames = true;
        if (Opt("--layout") is string lay && Enum.TryParse<ShelfLayout>(lay, true, out var sl)) settings.Layout = sl;
        if (Opt("--shelf-icon") is not null) settings.ShelfIconSize = ShelfSettings.ClampIcon(Num("--shelf-icon", 44));
        else if (Opt("--icon") is not null) settings.ShelfIconSize = settings.IconSize;
        if (Opt("--view") is string view && Opt("--open") is string viewGroup)
        {
            var gv = view switch { "list" => GroupView.List, "named" => GroupView.NamedIcons, _ => GroupView.Icons };
            settings.SetGroupStyle(viewGroup, new GroupStyle { View = gv });
        }
        Theme.Background = settings.Background;
        if (theme == "windows") Theme.Apply(ThemeChoice.Windows); else Theme.Apply(theme == "dark" || (theme == null && Theme.SystemIsDark()));

        var usage = new UsageStore(Path.Combine(Path.GetTempPath(), "launchtoaster-render-usage.json"));
        UIElement content;
        switch (Opt("--window"))
        {
            case "glyphs":
            {
                // Developer aid: a labeled grid of icon-font codepoints, to pick group icons from.
                var wrap = new WrapPanel();
                foreach (var hex in (Opt("--codes") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var cell = new StackPanel { Width = 64, Margin = new Thickness(2) };
                    cell.Children.Add(new TextBlock
                    {
                        Text = char.ConvertFromUtf32(Convert.ToInt32(hex, 16)), FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center,
                        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                        Foreground = (Brush)Application.Current.Resources["TextPrimary"],
                    });
                    cell.Children.Add(new TextBlock { Text = hex, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.Gray });
                    wrap.Children.Add(cell);
                }
                content = wrap;
                break;
            }
            case "settings":
            {
                // The settings form needs a host; one that's never started or shown has no side effects.
                var win = new SettingsWindow(new MainWindow(settings, usage), settings);
                // For documentation screenshots: show a generic path instead of the real one.
                if (Opt("--library-label") is string label) win.LibraryBox.Text = label;
                content = Detach(win);
                break;
            }
            case "appicon":
            {
                // The per-app icon picker, for an app in the library (--app "Name").
                var app = Opt("--app") ?? "";
                var link = Directory.EnumerateFiles(settings.LibraryPath, "*.lnk", SearchOption.AllDirectories)
                    .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), app, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"No app named {app} in {settings.LibraryPath}");
                IconSources.Configure(settings);
                Window? picker = null;
                AppIconPicker.Ask(null, app, link, settings.GetAppIcon(Path.GetFileName(link)), show: w =>
                {
                    picker = w;
                    w.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    return null;
                });
                content = Detach(picker!);
                break;
            }
            case "startapps":
            {
                // "Add from Start…". --apps "Calculator,Clock" limits the list to those (for screenshots).
                var only = (Opt("--apps") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var task = StartAppPicker.LoadAsync();
                Wait(task);
                var apps = task.Result.Where(a => only.Length == 0 || only.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).ToList();
                foreach (var a in apps.Take(30)) a.LoadIconNow();
                Window? picker = null;
                StartAppPicker.Ask(null, apps, new[] { "The shelf (pinned)", "Media" }, 1, show: w =>
                {
                    picker = w;
                    w.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    var list = FindChild<ListBox>((DependencyObject)w.Content);
                    if (list != null && list.Items.Count > 1) { list.SelectedItems.Add(list.Items[0]); list.SelectedItems.Add(list.Items[1]); }
                    return null;
                });
                content = Detach(picker!);
                break;
            }
            case "import":
            case "welcome":
            {
                var win = new ImportWindow(settings, welcome: Opt("--window") == "welcome");
                if (args.Contains("--scan")) Wait(win.ScanAsync());
                content = Detach(win);
                break;
            }
            default:
            {
                var panel = new ShelfPanel(settings, usage, offscreen: true);
                if (Opt("--search") is string q) { panel.FocusSearch(); panel.SearchText = q; }
                if (Opt("--open") is string folder) panel.OpenFolderByName(folder);
                // --sub "Screens/2026" drills into sub-folders of the open group; --sort date-desc orders the last one.
                foreach (var sub in (Opt("--sub") ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries)) panel.OpenSubFolderByName(sub);
                if (Opt("--sort") is string sortArg && Enum.TryParse<FolderSortKey>(sortArg.Split('-')[0], true, out var sortKey))
                    panel.SortSubFolder(new FolderSort(sortKey, sortArg.EndsWith("-desc", StringComparison.OrdinalIgnoreCase)));
                // --hover search|pin|menu draws that column button as it looks under the cursor.
                if (Opt("--hover") is string hover)
                {
                    var b = hover switch { "search" => panel.ColumnSearchButton, "pin" or "mode" => panel.ColumnModeButton, _ => panel.ColumnMenuButton };
                    panel.SetChromeShown(true);
                    b.ApplyTemplate();
                    (b.Template.FindName("Tint", b) as Border)?.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                }
                content = panel;
                if (panel.ColumnLayout)
                {
                    // Draw the column at its real width, centered, with any open flyout beside it placed
                    // as it is live (the render's height stands in for the screen's work area).
                    panel.Width = settings.ShelfIconSize + 12;
                    panel.VerticalAlignment = VerticalAlignment.Center;
                    var row = new Canvas { Width = width, Height = height };
                    row.Children.Add(panel);
                    Layout1(panel, panel.Width, height);
                    double panelTop = Math.Max(0, (height - panel.ActualHeight) / 2);
                    Canvas.SetTop(panel, panelTop);
                    panel.VerticalAlignment = VerticalAlignment.Top;
                    Layout1(row, width, height);
                    if (panel.DetachFlyoutForRender() is FrameworkElement fly)
                    {
                        row.Children.Add(fly);
                        Layout1(row, width, height);
                        double top = panelTop + panel.FlyoutTop(fly.ActualHeight, -panelTop, height - panelTop);
                        Canvas.SetLeft(fly, panel.Width + 4);
                        Canvas.SetTop(fly, top);
                    }
                    content = row;
                }
                break;
            }
        }
        // --backdrop #RRGGBB stands in for the wallpaper behind a see-through shelf.
        Brush backdrop = Opt("--backdrop") is string bd
            ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(bd))
            : (Brush)Application.Current.Resources["PanelBg"];
        var host = new Border { Child = content, Width = width, Height = height, Background = backdrop };

        void Layout()
        {
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
        }
        Layout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Layout();

        var bmp = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(host);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var fs = File.Create(output);
        png.Save(fs);
    }

    static void Layout1(UIElement e, double w, double h)
    {
        e.Measure(new Size(w, h));
        e.Arrange(new Rect(0, 0, w, h));
        e.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            if (child is T t || FindChild<T>(child) is T t2 && (t = t2) != null) return t;
        return null;
    }

    static UIElement Detach(Window win)
    {
        var content = (UIElement)win.Content;
        win.Content = null;
        if (content is FrameworkElement fe)
        {
            // Window-level resources (styles) stay reachable after the content leaves the window.
            foreach (var key in win.Resources.Keys) fe.Resources[key] = win.Resources[key];
            TextElement.SetFontFamily(fe, win.FontFamily);
            TextElement.SetFontSize(fe, win.FontSize);
            TextElement.SetForeground(fe, (Brush)Application.Current.Resources["TextPrimary"]);
        }
        return content;
    }

    static void Wait(System.Threading.Tasks.Task task)
    {
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, System.Threading.Tasks.TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
