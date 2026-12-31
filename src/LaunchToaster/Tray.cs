using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using LaunchToaster.Core;
using Media = System.Windows.Media;

namespace LaunchToaster;

/// <summary>
/// Notification-area icon that doubles as a launcher. Left-click shows the shelf; right-click lists
/// pinned apps and every group (each opens a submenu of its apps), then the options.
/// </summary>
sealed class Tray : IDisposable
{
    readonly NotifyIcon _icon;
    readonly MainWindow _main;
    readonly ShelfSettings _settings;
    readonly Dictionary<string, Image?> _images = new(StringComparer.OrdinalIgnoreCase);

    public Tray(MainWindow main, ShelfSettings settings)
    {
        _main = main;
        _settings = settings;
        var strip = new ContextMenuStrip { ImageScalingSize = SystemInformation.SmallIconSize, ShowImageMargin = true };
        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = $"LaunchToaster {AppInfo.Version}",
            Visible = true,
            ContextMenuStrip = strip,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _main.ShowPanel(); };
        strip.Opening += (_, _) => Build(strip);
        // NotifyIcon re-adds itself when Explorer restarts; nothing else to do here.
    }

    static Icon LoadIcon()
    {
        try
        {
            var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/shelf.ico"))?.Stream;
            if (stream != null) return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch { }
        return SystemIcons.Application;
    }

    /// <summary>
    /// Removes menu items and frees them: a cleared item that isn't disposed keeps its submenu's
    /// window and handles, which piled up a little every time the tray menu was opened. The cached
    /// icons are shared, so they're detached first, not disposed.
    /// </summary>
    static void Free(ToolStripItemCollection items)
    {
        var old = new ToolStripItem[items.Count];
        items.CopyTo(old, 0);
        items.Clear();
        foreach (var item in old)
        {
            if (item is ToolStripMenuItem mi) Free(mi.DropDownItems);
            item.Image = null;
            item.Dispose();
        }
    }

    void Build(ContextMenuStrip strip)
    {
        Free(strip.Items);
        ToolStripMenuItem Item(string text, Action action, bool check = false, Image? image = null)
        {
            var mi = new ToolStripMenuItem(text, image) { Checked = check };
            mi.Click += (_, _) => action();
            return mi;
        }

        var sections = _main.Panel.AllSections;

        // Pinned apps first, straight in the menu.
        var pinned = sections.FirstOrDefault(s => s.IsPinned);
        if (pinned != null && pinned.Items.Count > 0)
        {
            foreach (var app in pinned.Items) strip.Items.Add(AppItem(app));
            strip.Items.Add(new ToolStripSeparator());
        }

        // Then each group as a submenu, filled when it opens (icons load on demand).
        foreach (var group in sections.Where(s => !s.IsPinned && s.Items.Count > 0))
        {
            var g = new ToolStripMenuItem(group.Name, GroupImage(group));
            g.DropDown.ImageScalingSize = strip.ImageScalingSize;
            g.DropDownItems.Add(new ToolStripMenuItem("…") { Enabled = false });
            var captured = group;
            g.DropDownOpening += (_, _) =>
            {
                Free(g.DropDownItems);
                foreach (var app in captured.Items) g.DropDownItems.Add(AppItem(app));
            };
            strip.Items.Add(g);
        }
        if (sections.Any(s => !s.IsPinned && s.Items.Count > 0)) strip.Items.Add(new ToolStripSeparator());

        strip.Items.Add(Item("Show shelf", () => _main.ShowPanel()));
        strip.Items.Add(Item("Search…", () => { _main.ShowPanel(); _main.Panel.FocusSearch(); }));
        strip.Items.Add(Item("Add from Start…", () => { _main.ShowPanel(); _main.Panel.AddFromStart(); }));
        strip.Items.Add(Item("Add app to shelf…", () => _main.Panel.AddAppToShelf()));

        var options = new ToolStripMenuItem("Options");
        options.DropDownItems.Add(Item("Docked", () => _main.SetMode(DockMode.Docked), _settings.Mode == DockMode.Docked));
        options.DropDownItems.Add(Item("Summoned", () => _main.SetMode(DockMode.Summoned), _settings.Mode == DockMode.Summoned));
        var edge = new ToolStripMenuItem("Screen edge");
        edge.DropDownItems.Add(Item("Left", () => _main.SetEdge(DockEdge.Left), _settings.Edge == DockEdge.Left));
        edge.DropDownItems.Add(Item("Right", () => _main.SetEdge(DockEdge.Right), _settings.Edge == DockEdge.Right));
        options.DropDownItems.Add(edge);
        bool startup = MainWindow.StartsWithWindows();
        options.DropDownItems.Add(Item("Start with Windows", () => MainWindow.SetStartWithWindows(!startup), startup));
        options.DropDownItems.Add(new ToolStripSeparator());
        options.DropDownItems.Add(Item("Import apps…", () => _main.ShowImport(null)));
        options.DropDownItems.Add(Item("Open library folder", () => ShelfPanel.OpenInExplorer(_settings.LibraryPath)));
        if (DesktopIcons.Visible() is bool iconsShown)
            options.DropDownItems.Add(Item(ShelfPanel.DesktopIconsLabel(iconsShown), _main.Panel.ToggleDesktopIcons));
        options.DropDownItems.Add(Item("Settings…", _main.ShowSettings));
        strip.Items.Add(options);
        strip.Items.Add(new ToolStripSeparator());
        // If the shelf ever stops responding, this gets a fresh copy without a trip to the Start menu.
        strip.Items.Add(Item("Restart LaunchToaster", _main.RestartApp));
        strip.Items.Add(Item("Exit", _main.ExitApp));
    }

    ToolStripMenuItem AppItem(ItemVM app)
    {
        var path = app.Path;
        var mi = new ToolStripMenuItem(app.Name, AppImage(path)) { Enabled = !app.IsBroken };
        if (app.IsBroken) mi.ToolTipText = "The app this points to is missing.";
        mi.Click += (_, _) => _main.Panel.LaunchPath(path);
        return mi;
    }

    Image? AppImage(string path)
    {
        if (_images.TryGetValue(path, out var cached)) return cached;
        Image? img = null;
        try { if (IconLoader.LoadNow(path) is BitmapSource src) img = ToBitmap(src, SystemInformation.SmallIconSize.Width); }
        catch { }
        return _images[path] = img;
    }

    /// <summary>The group's colored tile with its glyph, drawn small for the menu.</summary>
    Image? GroupImage(SectionVM group)
    {
        var key = "group:" + group.SettingsKey + "|" + group.Glyph + "|" + group.TileBrush;
        if (_images.TryGetValue(key, out var cached)) return cached;
        Image? img = null;
        try
        {
            int px = SystemInformation.SmallIconSize.Width;
            var visual = new Media.DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRoundedRectangle(group.TileBrush, null, new System.Windows.Rect(0, 0, px, px), px * 0.22, px * 0.22);
                var text = new Media.FormattedText(group.Glyph, System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    new Media.Typeface(new Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal),
                    px * 0.62, Media.Brushes.White, 1.0);
                dc.DrawText(text, new System.Windows.Point((px - text.Width) / 2, (px - text.Height) / 2));
            }
            var rtb = new RenderTargetBitmap(px, px, 96, 96, Media.PixelFormats.Pbgra32);
            rtb.Render(visual);
            img = ToBitmap(rtb, px);
        }
        catch { }
        return _images[key] = img;
    }

    /// <summary>WPF bitmap → GDI+ bitmap at the menu's icon size, scaled smoothly.</summary>
    static Image ToBitmap(BitmapSource src, int size)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        using var full = new Bitmap(ms);
        var small = new Bitmap(size, size);
        using var g = Graphics.FromImage(small);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(full, 0, 0, size, size);
        return small;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        foreach (var img in _images.Values) img?.Dispose();
    }
}
