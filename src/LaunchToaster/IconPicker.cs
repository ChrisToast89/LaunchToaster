using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using LaunchToaster.Core;
using GroupStyle = LaunchToaster.Core.GroupStyle;

namespace LaunchToaster;

/// <summary>Pick a group's tile: a glyph from the Windows icon font and a colour, or a preview of its apps.</summary>
static class IconPicker
{
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <returns>The chosen style; null if cancelled. "Reset" returns an empty style (back to automatic).</returns>
    public static GroupStyle? Ask(Window? owner, string group, string glyph, string color, bool preview, System.Collections.Generic.IEnumerable<string>? themeColors = null)
    {
        string chosenGlyph = glyph, chosenColor = color;
        GroupStyle? result = null;

        var sample = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0) };
        var sampleGlyph = new TextBlock { FontFamily = IconFont, FontSize = 28, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sample.Child = sampleGlyph;
        void Refresh()
        {
            sample.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(chosenColor));
            sampleGlyph.Text = GroupIcons.GlyphText(chosenGlyph);
        }

        var glyphs = new UniformGrid { Columns = 10, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var hex in GroupIcons.Choices)
        {
            var h = hex;
            var b = new ToggleButton
            {
                Content = GroupIcons.GlyphText(hex), FontFamily = IconFont, FontSize = 18,
                Width = 38, Height = 38, Margin = new Thickness(2), IsChecked = hex == glyph,
                ToolTip = hex,
            };
            System.Windows.Automation.AutomationProperties.SetName(b, $"Icon {hex}");
            b.Click += (_, _) =>
            {
                chosenGlyph = h;
                foreach (var other in glyphs.Children.OfType<ToggleButton>()) other.IsChecked = other == b;
                Refresh();
            };
            glyphs.Children.Add(b);
        }

        var colors = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var hex in (themeColors ?? Enumerable.Empty<string>()).Concat(GroupIcons.Palette).Distinct())
        {
            var h = hex;
            var swatch = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(2),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                Template = SwatchTemplate(),
                ToolTip = hex,
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"Colour {hex}");
            swatch.Click += (_, _) => { chosenColor = h; Refresh(); };
            colors.Children.Add(swatch);
        }

        var previewCheck = new CheckBox { Content = "Show the group's apps on the tile instead", IsChecked = preview, Margin = new Thickness(0, 14, 0, 0) };

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        var reset = new Button { Content = "Automatic", MinWidth = 84, ToolTip = "Pick the icon and colour from the group's name" };
        var buttons = new DockPanel { Margin = new Thickness(0, 18, 0, 0), LastChildFill = false };
        DockPanel.SetDock(reset, Dock.Left);
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(reset);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var header = new DockPanel();
        header.Children.Add(sample);
        header.Children.Add(new TextBlock { Text = group, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(header);
        root.Children.Add(glyphs);
        root.Children.Add(colors);
        root.Children.Add(previewCheck);
        root.Children.Add(buttons);

        var win = new Window
        {
            Title = $"Icon for {group}",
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
        ok.Click += (_, _) =>
        {
            result = new GroupStyle { Glyph = chosenGlyph, Color = chosenColor, Preview = previewCheck.IsChecked == true };
            win.DialogResult = true;
        };
        reset.Click += (_, _) => { result = new GroupStyle(); win.DialogResult = true; };
        Refresh();
        win.ShowDialog();
        return result;
    }

    static ControlTemplate SwatchTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        t.VisualTree = border;
        return t;
    }
}
