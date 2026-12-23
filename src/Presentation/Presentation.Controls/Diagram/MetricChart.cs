using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.ViewModels.Pages;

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

    static MetricChart() => AffectsRender<MetricChart>(PointsProperty, StrokeProperty, UnitProperty);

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

    /// <summary>Unit of the values, as the report names it.</summary>
    public static readonly StyledProperty<string?> UnitProperty = AvaloniaProperty.Register<MetricChart, string?>(nameof(Unit));

    private const double Left = 72;
    private const double Bottom = 18;
    private const double Top = 8;
    private int _hover = -1;

    /// <summary>Unit of the values.</summary>
    public string? Unit
    {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        Hover(e.GetPosition(this).X);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    private void Hover(double x)
    {
        if (Points is not { Count: > 0 } points)
        {
            return;
        }

        var scale = ScaleOf(points);
        var nearest = 0;
        var distance = double.MaxValue;
        for (var i = 0; i < points.Count; i++)
        {
            var d = Math.Abs(scale.Map(points[i]).X - x);
            if (d < distance)
            {
                (nearest, distance) = (i, d);
            }
        }

        if (nearest != _hover)
        {
            _hover = nearest;
            InvalidateVisual();
        }
    }

    // The extremes are found once per drawing, not once per point.
    private Scale ScaleOf(IReadOnlyList<MetricPointDto> points) => new(
        points[0].AtUtc,
        points.Count == 1 ? 0 : Math.Max((points[^1].AtUtc - points[0].AtUtc).TotalSeconds, 1),
        points.Min(p => p.Value),
        points.Max(p => p.Value),
        Math.Max(Bounds.Width - Left - 4, 1),
        Math.Max(Bounds.Height - Top - Bottom, 1));

    private readonly record struct Scale(DateTimeOffset First, double Seconds, double Min, double Max, double Width, double Height)
    {
        public Point Map(MetricPointDto point) => new(
            Left + (Seconds <= 0 ? Width / 2 : (point.AtUtc - First).TotalSeconds / Seconds * Width), Y(point.Value));

        public double Y(double value) => Max - Min <= 0 ? Top + Height / 2 : Top + (1 - (value - Min) / (Max - Min)) * Height;
    }

    private FormattedText Label(string text) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11,
        this.TryFindResource("SystemControlForegroundBaseMediumBrush", ActualThemeVariant, out var brush) && brush is IBrush b ? b : Brushes.Gray);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // The background makes the whole chart answer to the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var axis = new Pen(Brushes.Gray, 1);
        var bottom = Bounds.Height - Bottom;
        context.DrawLine(axis, new Point(Left, Top), new Point(Left, bottom));
        context.DrawLine(axis, new Point(Left, bottom), new Point(Bounds.Width, bottom));
        if (Points is not { Count: > 0 } points)
        {
            return;
        }

        var unit = Unit ?? "count";
        var scale = ScaleOf(points);
        var (min, max) = (scale.Min, scale.Max);
        var averageY = scale.Y(points.Average(p => p.Value));

        // Values on the left: highest, lowest (only the one value when the line is flat); times at the bottom.
        void Value(double value, double y)
        {
            var label = Label(MetricsViewModel.Format(value, unit));
            context.DrawText(label, new Point(Math.Max(Left - label.Width - 6, 0), y - label.Height / 2));
        }

        if (max - min <= 0)
        {
            Value(max, averageY);
        }
        else
        {
            Value(max, Top);
            Value(min, bottom);
            context.DrawLine(new Pen(Brushes.Gray, 1) { DashStyle = DashStyle.Dash }, new Point(Left, averageY), new Point(Bounds.Width, averageY));
        }

        var start = Label(points[0].AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        context.DrawText(start, new Point(Left, bottom + 2));
        var end = Label(points[^1].AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        context.DrawText(end, new Point(Math.Max(Bounds.Width - end.Width, Left), bottom + 2));

        IBrush line = Stroke ?? (this.TryFindResource("SystemAccentColor", ActualThemeVariant, out var accent) && accent is Color color
            ? new SolidColorBrush(color)
            : Brushes.SteelBlue);
        var pen = new Pen(line, 2, lineJoin: PenLineJoin.Round);
        if (points.Count == 1)
        {
            context.DrawEllipse(pen.Brush, null, scale.Map(points[0]), 3, 3);
        }
        else
        {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(scale.Map(points[0]), false);
                for (var i = 1; i < points.Count; i++)
                {
                    ctx.LineTo(scale.Map(points[i]));
                }

                ctx.EndFigure(false);
            }

            context.DrawGeometry(null, pen, geometry);
        }

        if (_hover >= 0 && _hover < points.Count)
        {
            var at = scale.Map(points[_hover]);
            context.DrawLine(axis, new Point(at.X, Top), new Point(at.X, bottom));
            context.DrawEllipse(line, null, at, 4, 4);
            var label = Label(points[_hover].AtUtc.ToLocalTime().ToString("T", CultureInfo.CurrentCulture) + " · " + MetricsViewModel.Format(points[_hover].Value, unit));
            var x = Math.Clamp(at.X + 8, Left, Math.Max(Bounds.Width - label.Width - 8, Left));
            var box = new Rect(x - 4, Top, label.Width + 8, label.Height + 4);
            context.DrawRectangle(
                this.TryFindResource("SystemControlBackgroundChromeMediumLowBrush", ActualThemeVariant, out var back) && back is IBrush fill ? fill : Brushes.White,
                axis, box, 3, 3);
            context.DrawText(label, new Point(x, Top + 2));
        }
    }
}
