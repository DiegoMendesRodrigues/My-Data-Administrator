using System.Globalization;
using Avalonia;
using Avalonia.Media;
using MyDataAdministrator.Presentation.ViewModels.Charts;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>Colors of a chart: the theme's on screen, black on white in the file.</summary>
internal sealed record ChartColors(IBrush Text, IBrush Background);

/// <summary>
/// Draws a <see cref="ChartModel"/> on screen and in the PNG (ADR-MDA-075). No series depends on color alone: each has its own
/// marker, line style and number.
/// </summary>
internal static class ChartPainter
{
    private const double Left = 76;
    private const double Bottom = 24;
    private const double LegendHeight = 20;

    private static readonly IBrush[] Palette =
    [
        new SolidColorBrush(Color.Parse("#2F7ED8")), new SolidColorBrush(Color.Parse("#D9730D")), new SolidColorBrush(Color.Parse("#2E9E5B")),
        new SolidColorBrush(Color.Parse("#C8455B")), new SolidColorBrush(Color.Parse("#8257C9")), new SolidColorBrush(Color.Parse("#0C97A8")),
        new SolidColorBrush(Color.Parse("#A67C00")), new SolidColorBrush(Color.Parse("#C24FA0")), new SolidColorBrush(Color.Parse("#5B6B7A")),
        new SolidColorBrush(Color.Parse("#6A8F1F")),
    ];

    private static readonly DashStyle?[] Dashes = [null, new([4, 2], 0), new([1, 2], 0), new([6, 2, 1, 2], 0), new([2, 2], 0)];

    public static Rect Plot(Size size) => new(Left, LegendHeight + 8, Math.Max(size.Width - Left - 8, 1), Math.Max(size.Height - LegendHeight - 8 - Bottom, 1));

    /// <summary>Index of the category or point under <paramref name="at"/>, or -1.</summary>
    public static int Hit(ChartModel model, Size size, Point at)
    {
        var count = model.Categories.Count;
        var plot = Plot(size);
        if (count == 0 || !plot.Inflate(8).Contains(at))
        {
            return -1;
        }

        switch (model.Kind)
        {
            case ChartKind.Pie:
                var center = plot.Center;
                var radius = Math.Min(plot.Width, plot.Height) / 2;
                var (dx, dy) = (at.X - center.X, at.Y - center.Y);
                var total = model.Series[0].Values.Sum(v => v ?? 0);
                if (total <= 0 || (dx * dx) + (dy * dy) > radius * radius)
                {
                    return -1;
                }

                var turn = (Math.Atan2(dy, dx) + (Math.PI / 2) + (2 * Math.PI)) % (2 * Math.PI) / (2 * Math.PI);
                var sum = 0d;
                for (var i = 0; i < count; i++)
                {
                    sum += (model.Series[0].Values[i] ?? 0) / total;
                    if (turn <= sum)
                    {
                        return i;
                    }
                }

                return -1;
            case ChartKind.Scatter:
                var (min, max) = Range(model);
                var best = -1;
                var distance = 100d;
                for (var i = 0; i < count; i++)
                {
                    foreach (var series in model.Series)
                    {
                        if (series.Values[i] is { } value)
                        {
                            var point = ScatterPoint(model, plot, i, value, min, max);
                            var d = Math.Sqrt(Math.Pow(point.X - at.X, 2) + Math.Pow(point.Y - at.Y, 2));
                            if (d < distance)
                            {
                                (best, distance) = (i, d);
                            }
                        }
                    }
                }

                return best;
            default:
                return Math.Clamp((int)((at.X - plot.X) / (plot.Width / count)), 0, count - 1);
        }
    }

    public static void Paint(DrawingContext context, ChartModel model, Size size, ChartColors colors, int hover)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(colors.Background, new Rect(size));
        var plot = Plot(size);
        if (model.Kind == ChartKind.Pie)
        {
            Pie(context, model, plot, colors);
        }
        else
        {
            Cartesian(context, model, plot, colors);
        }

        if (hover >= 0 && hover < model.Categories.Count)
        {
            Tip(context, model, plot, colors, hover);
        }
    }

    private static (double Min, double Max) Range(ChartModel model)
    {
        var values = model.Series.SelectMany(s => s.Values).Where(v => v is not null).Select(v => v!.Value).ToList();
        if (values.Count == 0)
        {
            return (0, 0);
        }

        // Bars start at zero, or their length would mislead.
        return model.Kind == ChartKind.Bar ? (Math.Min(0, values.Min()), Math.Max(0, values.Max())) : (values.Min(), values.Max());
    }

    private static Point ScatterPoint(ChartModel model, Rect plot, int i, double value, double min, double max)
    {
        var (first, last) = (model.X.Min(), model.X.Max());
        var x = last - first <= 0 ? plot.Center.X : plot.X + ((model.X[i] - first) / (last - first) * plot.Width);
        return new Point(x, ChartAxes.ValueY(value, min, max, plot.Y, plot.Height));
    }

    private static void Cartesian(DrawingContext context, ChartModel model, Rect plot, ChartColors colors)
    {
        var axis = new Pen(Brushes.Gray, 1);
        ChartAxes.Draw(context, axis, plot.X, plot.Y, plot.Bottom, plot.Right);
        var (min, max) = Range(model);
        foreach (var value in max - min <= 0 ? [max] : new[] { max, min + ((max - min) / 2), min })
        {
            var y = ChartAxes.ValueY(value, min, max, plot.Y, plot.Height);
            var label = ChartAxes.Label(value.ToString("#,0.###", CultureInfo.CurrentCulture), colors.Text);
            context.DrawText(label, new Point(Math.Max(plot.X - label.Width - 6, 0), y - (label.Height / 2)));
        }

        var count = model.Categories.Count;
        var slot = plot.Width / count;
        if (model.Kind == ChartKind.Scatter)
        {
            var first = ChartAxes.Label(model.X.Min().ToString("#,0.###", CultureInfo.CurrentCulture), colors.Text);
            context.DrawText(first, new Point(plot.X, plot.Bottom + 4));
            var last = ChartAxes.Label(model.X.Max().ToString("#,0.###", CultureInfo.CurrentCulture), colors.Text);
            context.DrawText(last, new Point(plot.Right - last.Width, plot.Bottom + 4));
        }
        else
        {
            // As many category names as fit side by side.
            var step = Math.Max(1, (int)Math.Ceiling(80 / slot));
            for (var i = 0; i < count; i += step)
            {
                var name = model.Categories[i];
                var label = ChartAxes.Label(name.Length > 12 ? name[..11] + "…" : name, colors.Text);
                context.DrawText(label, new Point(Math.Min(plot.X + (i * slot) + (slot / 2) - (label.Width / 2), plot.Right - label.Width), plot.Bottom + 4));
            }
        }

        var legendX = plot.X;
        for (var s = 0; s < model.Series.Count; s++)
        {
            var series = model.Series[s];
            var brush = Palette[s % Palette.Length];
            Marker(context, s, new Point(legendX + 5, 10), brush, 5);
            var label = ChartAxes.Label($"{s + 1}. {series.Name}", colors.Text);
            context.DrawText(label, new Point(legendX + 14, 10 - (label.Height / 2)));
            legendX += label.Width + 30;

            switch (model.Kind)
            {
                case ChartKind.Bar:
                    var width = Math.Max(slot * 0.8 / model.Series.Count, 1);
                    var zero = ChartAxes.ValueY(0, min, max, plot.Y, plot.Height);
                    for (var i = 0; i < count; i++)
                    {
                        if (series.Values[i] is { } value)
                        {
                            var x = plot.X + (i * slot) + (slot * 0.1) + (s * width);
                            var y = ChartAxes.ValueY(value, min, max, plot.Y, plot.Height);
                            context.DrawRectangle(brush, new Pen(colors.Text, width > 4 ? 0.5 : 0), new Rect(x, Math.Min(y, zero), width, Math.Max(Math.Abs(zero - y), 1)));
                            if (width >= 10 && model.Series.Count > 1)
                            {
                                Marker(context, s, new Point(x + (width / 2), Math.Min(y, zero) - 6), brush, 4);
                            }
                        }
                    }

                    break;
                case ChartKind.Line:
                    var pen = new Pen(brush, 2, Dashes[s % Dashes.Length], lineJoin: PenLineJoin.Round);
                    Point? previous = null;
                    for (var i = 0; i < count; i++)
                    {
                        if (series.Values[i] is not { } value)
                        {
                            previous = null;
                            continue;
                        }

                        var point = new Point(plot.X + (i * slot) + (slot / 2), ChartAxes.ValueY(value, min, max, plot.Y, plot.Height));
                        if (previous is { } from)
                        {
                            context.DrawLine(pen, from, point);
                        }

                        if (slot >= 12 || count == 1)
                        {
                            Marker(context, s, point, brush, 4);
                        }

                        previous = point;
                    }

                    break;
                default:
                    for (var i = 0; i < count; i++)
                    {
                        if (series.Values[i] is { } value)
                        {
                            Marker(context, s, ScatterPoint(model, plot, i, value, min, max), brush, 4);
                        }
                    }

                    break;
            }
        }
    }

    // Circle, square, triangle, diamond and cross; filled for the first five series and hollow for the others.
    private static void Marker(DrawingContext context, int series, Point at, IBrush brush, double r)
    {
        var fill = series < 5 ? brush : null;
        var pen = new Pen(brush, 1.5);
        switch (series % 5)
        {
            case 0:
                context.DrawEllipse(fill, pen, at, r, r);
                break;
            case 1:
                context.DrawRectangle(fill, pen, new Rect(at.X - r, at.Y - r, 2 * r, 2 * r));
                break;
            case 2:
                context.DrawGeometry(fill, pen, Polygon(new(at.X, at.Y - r), new(at.X + r, at.Y + r), new(at.X - r, at.Y + r)));
                break;
            case 3:
                context.DrawGeometry(fill, pen, Polygon(new(at.X, at.Y - r), new(at.X + r, at.Y), new(at.X, at.Y + r), new(at.X - r, at.Y)));
                break;
            default:
                context.DrawLine(pen, new(at.X - r, at.Y - r), new(at.X + r, at.Y + r));
                context.DrawLine(pen, new(at.X - r, at.Y + r), new(at.X + r, at.Y - r));
                break;
        }
    }

    private static StreamGeometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(points[0], true);
        foreach (var point in points.Skip(1))
        {
            ctx.LineTo(point);
        }

        ctx.EndFigure(true);
        return geometry;
    }

    private static void Pie(DrawingContext context, ChartModel model, Rect plot, ChartColors colors)
    {
        var series = model.Series[0];
        var total = series.Values.Sum(v => v ?? 0);
        var center = plot.Center;
        var radius = Math.Min(plot.Width, plot.Height) / 2;
        var title = ChartAxes.Label(series.Name, colors.Text);
        context.DrawText(title, new Point(plot.X, 4));
        if (total <= 0)
        {
            return;
        }

        var border = new Pen(colors.Background, 2);
        var angle = -Math.PI / 2;
        Point At(double a, double r) => new(center.X + (r * Math.Cos(a)), center.Y + (r * Math.Sin(a)));
        for (var i = 0; i < series.Values.Count; i++)
        {
            var share = (series.Values[i] ?? 0) / total;
            if (share <= 0)
            {
                continue;
            }

            var sweep = share * 2 * Math.PI;
            var brush = Palette[i % Palette.Length];
            if (share >= 0.9999)
            {
                context.DrawEllipse(brush, border, center, radius, radius);
            }
            else
            {
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    ctx.BeginFigure(center, true);
                    ctx.LineTo(At(angle, radius));
                    ctx.ArcTo(At(angle + sweep, radius), new Size(radius, radius), 0, share > 0.5, SweepDirection.Clockwise);
                    ctx.EndFigure(true);
                }

                context.DrawGeometry(brush, border, geometry);
            }

            // The number of the slice is the one of its row in the table below the chart.
            if (share > 0.03)
            {
                var label = ChartAxes.Label((i + 1).ToString(CultureInfo.CurrentCulture), colors.Text, 12);
                var at = At(angle + (sweep / 2), radius * 0.68);
                context.DrawRectangle(colors.Background, null, new Rect(at.X - (label.Width / 2) - 3, at.Y - (label.Height / 2), label.Width + 6, label.Height), 3, 3);
                context.DrawText(label, new Point(at.X - (label.Width / 2), at.Y - (label.Height / 2)));
            }

            angle += sweep;
        }
    }

    private static void Tip(DrawingContext context, ChartModel model, Rect plot, ChartColors colors, int hover)
    {
        var values = model.Series.Select((s, i) => (model.Series.Count > 1 ? $"{i + 1}. " : string.Empty)
            + (s.Values[hover] is { } v ? v.ToString("#,0.######", CultureInfo.CurrentCulture) : "—"));
        var label = ChartAxes.Label($"{model.Categories[hover]} · {string.Join(" · ", values)}", colors.Text);
        var anchor = model.Kind == ChartKind.Pie ? plot.X : plot.X + ((hover + 0.5) * plot.Width / model.Categories.Count);
        ChartAxes.Tip(context, label, anchor, plot.X, plot.Right, plot.Y, colors.Background, new Pen(Brushes.Gray, 1));
    }
}
