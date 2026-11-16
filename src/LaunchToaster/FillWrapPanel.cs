using System;
using System.Windows;
using System.Windows.Controls;
using LaunchToaster.Core;

namespace LaunchToaster;

/// <summary>
/// A wrap panel whose cells stretch so every row fills the width exactly. As the icon size
/// shrinks, <see cref="MinItemWidth"/> drops and more columns fit.
/// </summary>
public sealed class FillWrapPanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(FillWrapPanel),
        new FrameworkPropertyMetadata(64.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (cols, cell) = GridMath.Layout(available.Width, MinItemWidth);
        double total = 0, rowHeight = 0;
        int col = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(cell, double.PositiveInfinity));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++col == cols) { total += rowHeight; rowHeight = 0; col = 0; }
        }
        total += rowHeight;
        double width = double.IsInfinity(available.Width) ? cols * cell : available.Width;
        return new Size(width, total);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (cols, cell) = GridMath.Layout(final.Width, MinItemWidth);
        double y = 0, rowHeight = 0;
        int col = 0;
        var row = new UIElement[cols];
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            row[col] = child;
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++col == cols) { Flush(); }
        }
        Flush();
        return final;

        void Flush()
        {
            for (int i = 0; i < col; i++)
                row[i].Arrange(new Rect(i * cell, y, cell, rowHeight));
            y += rowHeight;
            rowHeight = 0;
            col = 0;
        }
    }
}
