using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>Axis, scale and tooltip shared by the monitoring chart and the chart of a result (component C5 of the Phase 11 plan).</summary>
internal static class ChartAxes
{
    /// <summary>Height of a value on an axis from <paramref name="min"/> to <paramref name="max"/>; a flat range sits in the middle.</summary>
    public static double ValueY(double value, double min, double max, double top, double height) =>
        max - min <= 0 ? top + (height / 2) : top + ((1 - ((value - min) / (max - min))) * height);

    /// <summary>The vertical axis at <paramref name="left"/> and the horizontal one at <paramref name="bottom"/>.</summary>
    public static void Draw(DrawingContext context, IPen pen, double left, double top, double bottom, double right)
    {
        context.DrawLine(pen, new Point(left, top), new Point(left, bottom));
        context.DrawLine(pen, new Point(left, bottom), new Point(right, bottom));
    }

    public static FormattedText Label(string text, IBrush brush, double size = 11) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    /// <summary>A framed label beside <paramref name="anchorX"/>, kept inside the chart.</summary>
    public static void Tip(
        DrawingContext context, FormattedText label, double anchorX, double left, double right, double top, IBrush fill, IPen border)
    {
        ArgumentNullException.ThrowIfNull(context);
        var x = Math.Clamp(anchorX + 8, left, Math.Max(right - label.Width - 8, left));
        context.DrawRectangle(fill, border, new Rect(x - 4, top, label.Width + 8, label.Height + 4), 3, 3);
        context.DrawText(label, new Point(x, top + 2));
    }
}
