using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MyDataAdministrator.Application.Contracts.Monitoring;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>A small line chart of one metric: the points over time, scaled to the window of the data.</summary>
public sealed class MetricChart : Control
{
    /// <summary>The points to draw, oldest first.</summary>
    public static readonly StyledProperty<IReadOnlyList<MetricPointDto>?> PointsProperty =
        AvaloniaProperty.Register<MetricChart, IReadOnlyList<MetricPointDto>?>(nameof(Points));

    /// <summary>The line color.</summary>
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<MetricChart, IBrush?>(nameof(Stroke));

    static MetricChart() => AffectsRender<MetricChart>(PointsProperty, StrokeProperty);

    /// <summary>The points to draw, oldest first.</summary>
    public IReadOnlyList<MetricPointDto>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    /// <summary>The line color.</summary>
    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        var axis = new Pen(Brushes.Gray, 1) { DashStyle = DashStyle.Dash };
        context.DrawLine(axis, new Point(0, bounds.Height - 0.5), new Point(bounds.Width, bounds.Height - 0.5));
        if (Points is not { Count: > 0 } points)
        {
            return;
        }

        var first = points[0].AtUtc;
        var span = Math.Max((points[^1].AtUtc - first).TotalSeconds, 1);
        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        var range = max - min;
        const double padding = 4;
        var plotHeight = Math.Max(bounds.Height - 2 * padding, 1);

        Point Map(MetricPointDto p) => new(
            points.Count == 1 ? bounds.Width / 2 : (p.AtUtc - first).TotalSeconds / span * bounds.Width,
            range <= 0 ? bounds.Height / 2 : padding + (1 - (p.Value - min) / range) * plotHeight);

        IBrush line = Stroke ?? (this.TryFindResource("SystemAccentColor", ActualThemeVariant, out var accent) && accent is Color color
            ? new SolidColorBrush(color)
            : Brushes.SteelBlue);
        var pen = new Pen(line, 2, lineJoin: PenLineJoin.Round);
        if (points.Count == 1)
        {
            context.DrawEllipse(pen.Brush, null, Map(points[0]), 3, 3);
            return;
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(Map(points[0]), false);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(Map(points[i]));
            }

            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}
