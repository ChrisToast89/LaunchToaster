using System;
using System.Windows;
using System.Windows.Media;
using LaunchToaster.Core;
using Microsoft.Win32;

namespace LaunchToaster;

/// <summary>Panel colours: light or dark, following Windows unless the user picked one.</summary>
static class Theme
{
    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    /// <summary>The Windows accent colour, or a default blue when it can't be read.</summary>
    static Color AccentColor(bool dark)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
            {
                var c = Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));
                // Keep it readable against the panel: lighten on dark, darken on light.
                double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
                if (dark && l < 0.45) c = Mix(c, Colors.White, 0.45 - l + 0.15);
                if (!dark && l > 0.6) c = Mix(c, Colors.Black, l - 0.6 + 0.15);
                return c;
            }
        }
        catch { }
        return dark ? Color.FromRgb(0x60, 0xCD, 0xFF) : Color.FromRgb(0x00, 0x67, 0xC0);
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static bool IsDark(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Dark => true,
        ThemeChoice.Light => false,
        _ => SystemIsDark(),
    };

    /// <summary>What sits behind the icons. Set before calling Apply.</summary>
    public static PanelBackground Background { get; set; } = PanelBackground.None;

    public static void Apply(ThemeChoice choice)
    {
        if (choice == ThemeChoice.Windows && WindowsPalette() is { } palette) ApplyWindows(palette);
        else Apply(IsDark(choice));
    }

    /// <summary>The Windows accent shades while the Windows theme is in use; null otherwise.</summary>
    public static Color[]? Shades { get; private set; }

    /// <summary>Raised after colours change (theme switched, or the Windows accent changed).</summary>
    public static event Action? Changed;

    /// <summary>
    /// Automatic group-tile colour under the Windows theme: a calm run of the accent from its mid
    /// shade at the top of the shelf to its deep shade at the bottom. Null when not using it.
    /// </summary>
    public static Color? GroupShade(int index, int count)
    {
        if (Shades is not { } p) return null;
        double t = count <= 1 ? 0 : index / (double)(count - 1);
        return Mix(p[2], p[5], t);
    }

    /// <summary>The tile colour for computed groups such as Recent.</summary>
    public static Color? NeutralShade => Shades is { } p ? Mix(p[5], p[6], 0.5) : null;

    /// <summary>
    /// The eight accent shades Windows derives from the accent colour (lightest to darkest, then a
    /// complement). The Start menu and taskbar are drawn from these when the accent is shown on them.
    /// </summary>
    static Color[]? WindowsPalette()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (key?.GetValue("AccentPalette") is not byte[] { Length: >= 32 } b) return null;
            var colors = new Color[8];
            for (int i = 0; i < 8; i++) colors[i] = Color.FromRgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
            return colors;
        }
        catch { return null; }
    }

    /// <summary>Start-menu look: the dark accent shade behind, white text, the light shade for highlights.</summary>
    static void ApplyWindows(Color[] p)
    {
        var r = Application.Current.Resources;
        void Brush(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }
        Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        Color background = p[5], deeper = p[6], edge = p[4], highlight = p[1];
        Brush("Accent", highlight);
        Brush("AccentSoft", Alpha(highlight, 0x90));
        Brush("DropBg", Alpha(highlight, 0x30));
        Brush("PanelBg", background);
        Brush("PanelEdge", Mix(background, edge, 0.6));
        Brush("TextPrimary", Colors.White);
        Brush("TextSecondary", Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
        Brush("HoverBg", Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        Brush("PressedBg", Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF));
        Brush("TileFallbackBg", Mix(background, Colors.White, 0.15));
        Brush("FolderBg", Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
        Brush("HandleBg", Alpha(Mix(edge, Colors.White, 0.2), 0xD0));
        ApplySurfaces(r, background, Mix(background, edge, 0.6), deeper);
        Application.Current.ThemeMode = ThemeMode.Dark;
        Shades = p;
        Changed?.Invoke();
    }

    static void ApplySurfaces(ResourceDictionary r, Color panel, Color edge, Color? bar = null)
    {
        void Brush(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }
        // Behind the icons. "None" is still 1/255 opaque: invisible, but it keeps the whole strip
        // clickable and droppable instead of letting clicks fall through to the window behind.
        Brush("PanelSurface", Background switch
        {
            PanelBackground.Solid => panel,
            PanelBackground.Translucent => Color.FromArgb(0xC8, panel.R, panel.G, panel.B),
            _ => Color.FromArgb(0x01, 0, 0, 0),
        });
        // Small backings that keep the column's buttons and bars readable on any wallpaper.
        var b2 = bar ?? panel;
        Brush("BarBg", Color.FromArgb(Background == PanelBackground.Solid ? (byte)0 : (byte)0xE0, b2.R, b2.G, b2.B));
        Brush("PanelEdgeLine", Background == PanelBackground.None ? Colors.Transparent : edge);
    }

    public static void Apply(bool dark)
    {
        var r = Application.Current.Resources;
        void Brush(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }
        Color Argb(uint v) => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

        var accent = AccentColor(dark);
        Brush("Accent", accent);
        Brush("AccentSoft", Color.FromArgb(0x80, accent.R, accent.G, accent.B));
        Brush("DropBg", Color.FromArgb(0x22, accent.R, accent.G, accent.B));

        if (dark)
        {
            Brush("PanelBg", Argb(0xFF202020));
            Brush("PanelEdge", Argb(0xFF3A3A3A));
            Brush("TextPrimary", Argb(0xFFF0F0F0));
            Brush("TextSecondary", Argb(0xFFA6A6A6));
            Brush("HoverBg", Argb(0x18FFFFFF));
            Brush("PressedBg", Argb(0x28FFFFFF));
            Brush("TileFallbackBg", Argb(0xFF3A3A3A));
            Brush("FolderBg", Argb(0x26FFFFFF));
            Brush("HandleBg", Argb(0xC0505050));
        }
        else
        {
            Brush("PanelBg", Argb(0xFFF5F5F5));
            Brush("PanelEdge", Argb(0xFFDADADA));
            Brush("TextPrimary", Argb(0xFF1B1B1B));
            Brush("TextSecondary", Argb(0xFF5E5E5E));
            Brush("HoverBg", Argb(0x12000000));
            Brush("PressedBg", Argb(0x22000000));
            Brush("TileFallbackBg", Argb(0xFFE2E2E2));
            Brush("FolderBg", Argb(0x14000000));
            Brush("HandleBg", Argb(0xC0B8B8B8));
        }

        ApplySurfaces(r, ((SolidColorBrush)r["PanelBg"]).Color, ((SolidColorBrush)r["PanelEdge"]).Color);
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
        Shades = null;
        Changed?.Invoke();
    }
}
