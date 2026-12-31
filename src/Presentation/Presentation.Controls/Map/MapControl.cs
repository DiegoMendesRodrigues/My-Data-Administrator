using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Presentation.Controls.Diagram;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Map;
using Geometry = MyDataAdministrator.Application.Abstractions.Spatial.Geometry;

namespace MyDataAdministrator.Presentation.Controls.Map;

/// <summary>
/// Draws the shapes of a result over the country outlines shipped with the application (RF-MDA-038, ADR-MDA-079). There are no
/// tiles and nothing is fetched. Coordinates are turned into screen ones here, in double precision, so projected coordinates of
/// millions of units do not tremble.
/// </summary>
public sealed class MapControl : Control
{
    private const double PointRadius = 4;
    private const double HitRadius = 6;

    // Farther than this from where the paths were built, single precision would start to show.
    private const double MaxShift = 10_000;

    private static readonly Lazy<IReadOnlyList<double[]>> Countries = new(LoadCountries);

    private readonly PanZoom _view = new(1e-9, 1e9);

    // The paths of the last drawing, in the screen coordinates of _builtOffset: dragging only moves them.
    private readonly Dictionary<Geometry, StreamGeometry> _paths = new(ReferenceEqualityComparer.Instance);
    private StreamGeometry? _outlines;
    private IReadOnlyList<MapShape>? _builtShapes;
    private double _builtZoom;
    private Vector _builtOffset;
    private MapViewModel? _model;

    /// <summary>Creates the control.</summary>
    public MapControl()
    {
        Focusable = true;
        ClipToBounds = true;
        DataContextChanged += (_, _) => Attach();
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>The outlines, as rings of longitude and latitude.</summary>
    internal static IReadOnlyList<double[]> Outlines => Countries.Value;

    /// <summary>Shows all the shapes, or the whole world when there is none.</summary>
    public void FitToView()
    {
        var (minX, minY, maxX, maxY) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var shape in _model?.Shapes ?? [])
        {
            foreach (var (x, y) in shape.Geometry.Vertices())
            {
                (minX, maxX) = (Math.Min(minX, x), Math.Max(maxX, x));
                (minY, maxY) = (Math.Min(minY, -y), Math.Max(maxY, -y));
            }
        }

        var geographic = _model?.IsGeographic != false;
        if (minX > maxX)
        {
            (minX, minY, maxX, maxY) = (-180, -90, 180, 90);
        }

        // A single point, or shapes in a line, still get an area around them.
        var smallest = geographic ? 0.2 : Math.Max(1, Math.Max(maxX - minX, maxY - minY) * 0.1);
        var width = Math.Max(maxX - minX, smallest) * 1.15;
        var height = Math.Max(maxY - minY, smallest) * 1.15;
        _view.Fit(new Rect((minX + maxX - width) / 2, (minY + maxY - height) / 2, width, height), Bounds.Size, double.MaxValue);
        InvalidateVisual();
    }

    /// <summary>Zooms around the middle.</summary>
    public void Zoom(double factor)
    {
        _view.ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), factor);
        InvalidateVisual();
    }

    /// <summary>The drawing as shown, in a PNG.</summary>
    public byte[] RenderPng()
    {
        var size = new PixelSize(Math.Max(1, (int)Bounds.Width), Math.Max(1, (int)Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(this);
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    /// <summary>Selects the shape under <paramref name="at"/>, if there is one.</summary>
    public void SelectAt(Point at)
    {
        if (_model is not null && HitTest(at) is { } shape)
        {
            _model.SelectedRow = shape.Row;
        }
    }

    /// <summary>Where a position of the map is on screen.</summary>
    public Point ToScreen(double x, double y) => _view.ToScreen(new Point(x, -y));

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var area = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(Color.Parse(dark ? "#1B2733" : "#EAF2FA")), area);
        if (_model is null)
        {
            return;
        }

        // All in the coordinates of the paths; the shift brings them to where the map is now.
        using (context.PushTransform(PreparePaths(_model.Shapes)))
        {
            DrawMap(context, _model, dark);
        }

        if (_model.IsGeographic)
        {
            var credit = new FormattedText(
                Strings.MapCredit, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 10,
                new SolidColorBrush(dark ? Colors.LightGray : Colors.DimGray));
            context.DrawText(credit, new Point(area.Width - credit.Width - 6, area.Height - credit.Height - 4));
        }
    }

    private void DrawMap(DrawingContext context, MapViewModel model, bool dark)
    {
        if (model.IsGeographic)
        {
            var land = new SolidColorBrush(Color.Parse(dark ? "#2E3B2F" : "#F4F1E6"));
            var border = new Pen(new SolidColorBrush(Color.Parse(dark ? "#6B7F6C" : "#A8A48F")), 1);
            context.DrawGeometry(land, border, _outlines ??= Path(Outlines, closed: true));
        }

        var stroke = new SolidColorBrush(Color.Parse(dark ? "#64B5F6" : "#1565C0"));
        var fill = new SolidColorBrush(Color.Parse(dark ? "#64B5F6" : "#1565C0"), 0.25);
        var pen = new Pen(stroke, 1.5);
        var selected = model.SelectedRow;
        foreach (var shape in model.Shapes)
        {
            if (!ReferenceEquals(shape.Row, selected))
            {
                Draw(context, shape.Geometry, stroke, fill, pen);
            }
        }

        var highlight = new SolidColorBrush(Color.Parse(dark ? "#FFB74D" : "#E65100"));
        foreach (var shape in model.Shapes)
        {
            if (ReferenceEquals(shape.Row, selected))
            {
                Draw(context, shape.Geometry, highlight, new SolidColorBrush(highlight.Color, 0.4), new Pen(highlight, 3));
            }
        }
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_view.AutoFit)
        {
            FitToView();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);
        _view.Wheel(e.GetPosition(this), e.Delta.Y);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        _view.Press(e.GetPosition(this));
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_view.Move(e.GetPosition(this)))
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        if (_view.Release())
        {
            SelectAt(e.GetPosition(this));
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Key is Key.D0 or Key.NumPad0)
        {
            FitToView();
            e.Handled = true;
        }
        else if (_view.Press(e.Key, Bounds.Size))
        {
            InvalidateVisual();
            e.Handled = true;
        }
    }

    private void Attach()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as MapViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        FitToView();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MapViewModel.Shapes) or nameof(MapViewModel.IsGeographic))
        {
            // New shapes are shown whole, unless the user already moved the map while they were arriving.
            if (_view.AutoFit || _model?.Shapes.Count == 0)
            {
                FitToView();
            }

            InvalidateVisual();
        }
        else if (e.PropertyName == nameof(MapViewModel.SelectedRow))
        {
            InvalidateVisual();
        }
    }

    /// <summary>Forgets the paths that no longer serve, and says how far the others moved since they were built.</summary>
    private Matrix PreparePaths(IReadOnlyList<MapShape> shapes)
    {
        var moved = _view.Offset - _builtOffset;
        if (_view.Zoom != _builtZoom || Math.Abs(moved.X) > MaxShift || Math.Abs(moved.Y) > MaxShift)
        {
            _paths.Clear();
            _outlines = null;
            _builtZoom = _view.Zoom;
            _builtOffset = _view.Offset;
            moved = default;
        }
        else if (!ReferenceEquals(shapes, _builtShapes))
        {
            _paths.Clear();
        }

        _builtShapes = shapes;
        return Matrix.CreateTranslation(moved);
    }

    // Only while drawing, after PreparePaths.
    private StreamGeometry Path(IReadOnlyList<double[]> rings, bool closed)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();
        path.SetFillRule(FillRule.EvenOdd);
        foreach (var ring in rings)
        {
            if (ring.Length < 4)
            {
                continue;
            }

            path.BeginFigure(Built(ring[0], ring[1]), closed);
            for (var i = 2; i + 1 < ring.Length; i += 2)
            {
                path.LineTo(Built(ring[i], ring[i + 1]));
            }

            path.EndFigure(closed);
        }

        return geometry;
    }

    // Where a position of the map was on screen when the paths were built.
    private Point Built(double x, double y) => new((x * _builtZoom) + _builtOffset.X, (-y * _builtZoom) + _builtOffset.Y);

    private void Draw(DrawingContext context, Geometry shape, IBrush stroke, IBrush fill, Pen pen)
    {
        switch (shape.Kind)
        {
            case GeometryKind.Point:
                if (shape.Rings[0] is [var x, var y, ..] && new Rect(Bounds.Size).Inflate(PointRadius + 1).Contains(ToScreen(x, y)))
                {
                    context.DrawEllipse(stroke, null, Built(x, y), PointRadius, PointRadius);
                }

                break;
            case GeometryKind.LineString:
            case GeometryKind.Polygon:
                var area = shape.Kind == GeometryKind.Polygon;
                if (!_paths.TryGetValue(shape, out var path))
                {
                    _paths[shape] = path = Path(shape.Rings, area);
                }

                context.DrawGeometry(area ? fill : null, pen, path);
                break;
            default:
                foreach (var part in shape.Parts)
                {
                    Draw(context, part, stroke, fill, pen);
                }

                break;
        }
    }

    // Points win over lines, and lines over areas; among equals, the one drawn last.
    private MapShape? HitTest(Point at)
    {
        (MapShape? Shape, int Rank) best = (null, 0);
        foreach (var shape in _model?.Shapes ?? [])
        {
            var rank = Hit(shape.Geometry, at);
            if (rank > 0 && rank >= best.Rank)
            {
                best = (shape, rank);
            }
        }

        return best.Shape;
    }

    private int Hit(Geometry shape, Point at)
    {
        switch (shape.Kind)
        {
            case GeometryKind.Point:
                return shape.Rings[0] is [var x, var y, ..] && Point.Distance(ToScreen(x, y), at) <= HitRadius ? 3 : 0;
            case GeometryKind.LineString:
                return Near(shape.Rings[0], at) ? 2 : 0;
            case GeometryKind.Polygon:
                var inside = false;
                foreach (var ring in shape.Rings)
                {
                    for (var i = 0; i + 3 < ring.Length; i += 2)
                    {
                        var a = ToScreen(ring[i], ring[i + 1]);
                        var b = ToScreen(ring[i + 2], ring[i + 3]);
                        if ((a.Y > at.Y) != (b.Y > at.Y) && at.X < a.X + ((at.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)))
                        {
                            inside = !inside;
                        }
                    }
                }

                return inside ? 1 : 0;
            default:
                return shape.Parts.Count == 0 ? 0 : shape.Parts.Max(p => Hit(p, at));
        }
    }

    private bool Near(double[] line, Point at)
    {
        for (var i = 0; i + 3 < line.Length; i += 2)
        {
            var a = ToScreen(line[i], line[i + 1]);
            var segment = ToScreen(line[i + 2], line[i + 3]) - a;
            var length = (segment.X * segment.X) + (segment.Y * segment.Y);
            var t = length == 0 ? 0 : Math.Clamp((((at.X - a.X) * segment.X) + ((at.Y - a.Y) * segment.Y)) / length, 0, 1);
            if (Point.Distance(a + (segment * t), at) <= HitRadius)
            {
                return true;
            }
        }

        return false;
    }

    // One ring per line, "longitude latitude longitude latitude …" (Natural Earth 1:110m, public domain).
    private static List<double[]> LoadCountries()
    {
        using var stream = AssetLoader.Open(new Uri("avares://MyDataAdministrator.Presentation.Controls/Assets/Map/countries-110m.txt"));
        using var reader = new StreamReader(stream);
        var rings = new List<double[]>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                rings.Add([.. line.Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture))]);
            }
        }

        return rings;
    }
}
