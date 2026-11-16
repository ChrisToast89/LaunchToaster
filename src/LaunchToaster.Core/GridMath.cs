namespace LaunchToaster.Core;

/// <summary>Layout rules for the icon grid. Pure functions so they can be unit tested.</summary>
public static class GridMath
{
    /// <summary>Below this icon size labels are hidden and names show as tooltips.</summary>
    public const double LabelThreshold = 36;

    public static bool ShowLabels(double iconSize) => iconSize >= LabelThreshold;

    /// <summary>Narrowest a grid cell may be for a given icon size.</summary>
    public static double MinCellWidth(double iconSize, bool labels) =>
        labels ? Math.Max(iconSize + 20, 64) : iconSize + 6;

    /// <summary>
    /// Fits as many columns as possible into <paramref name="available"/> without any cell
    /// going below <paramref name="minCell"/>, then stretches cells to fill the row exactly.
    /// </summary>
    public static (int Columns, double CellWidth) Layout(double available, double minCell)
    {
        if (double.IsNaN(available) || double.IsInfinity(available) || available <= 0)
            return (1, Math.Max(minCell, 0));
        if (minCell <= 0) minCell = 1;
        int cols = Math.Max(1, (int)Math.Floor(available / minCell));
        return (cols, available / cols);
    }
}
