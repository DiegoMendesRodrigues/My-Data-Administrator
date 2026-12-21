namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Keeps a window inside the usable area of the screen, whatever the display scale.</summary>
public static class WindowFit
{
    /// <summary>Share of the usable area a window may take, so the title bar and borders stay reachable.</summary>
    public const double MaxShare = 0.95;

    /// <summary>
    /// Returns the size (in device-independent units) that fits the usable area: the wanted size, reduced when
    /// the area, divided by the display <paramref name="scaling"/>, is smaller.
    /// </summary>
    /// <param name="wantedWidth">Wanted width in device-independent units.</param>
    /// <param name="wantedHeight">Wanted height in device-independent units.</param>
    /// <param name="areaWidth">Usable width in physical pixels.</param>
    /// <param name="areaHeight">Usable height in physical pixels.</param>
    /// <param name="scaling">Display scale (1.5 for 150%).</param>
    public static (double Width, double Height) Fit(double wantedWidth, double wantedHeight, double areaWidth, double areaHeight, double scaling)
    {
        var scale = scaling > 0 ? scaling : 1;
        return (
            Math.Min(wantedWidth, Math.Floor(areaWidth / scale * MaxShare)),
            Math.Min(wantedHeight, Math.Floor(areaHeight / scale * MaxShare)));
    }
}
