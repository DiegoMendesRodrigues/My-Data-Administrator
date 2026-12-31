using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Map;

/// <summary>
/// The shapes of the rows of a result (RF-MDA-038, ADR-MDA-079). The work is local except the reprojection of other reference
/// systems, done by the server of the rows. Nothing here reaches a network service, a log or the audit.
/// </summary>
public sealed partial class MapViewModel : ViewModelBase
{
    /// <summary>Most shapes drawn at once.</summary>
    public const int MaxShapes = 10_000;

    /// <summary>Most vertices kept of one shape; above it the shape is simplified.</summary>
    public const int MaxVerticesPerShape = 20_000;

    private const int Wgs84 = 4326;
    private const int ProgressEvery = 500;
    private const int ReprojectionBatch = 500;
    private const double EarthRadius = 6_378_137;
    private const string Geographic = "geographic";
    private const string Plane = "plane";

    private readonly ResultGridViewModel _grid;
    private CancellationTokenSource? _run;
    private bool _choosing;
    private IReadOnlyList<MapShape> _geographic = [];
    private IReadOnlyList<MapShape> _plane = [];

    internal MapViewModel(ResultGridViewModel grid)
    {
        _grid = grid;
        Layers = [new(Geographic, Strings.MapLayerGeographic), new(Plane, Strings.MapLayerPlane)];
        _layer = Layers[0];
    }

    /// <summary>The spatial columns, or the numeric ones when there is none.</summary>
    public ObservableCollection<ChoiceItem> Columns { get; } = [];

    /// <summary>The geographic and plane layers.</summary>
    public IReadOnlyList<ChoiceItem> Layers { get; }

    /// <summary>The spatial column drawn.</summary>
    [ObservableProperty]
    private ChoiceItem? _column;

    /// <summary>The column with the latitude.</summary>
    [ObservableProperty]
    private ChoiceItem? _latitude;

    /// <summary>The column with the longitude.</summary>
    [ObservableProperty]
    private ChoiceItem? _longitude;

    /// <summary>The layer shown when both have shapes.</summary>
    [ObservableProperty]
    private ChoiceItem _layer;

    /// <summary>Whether shapes without reference system are longitude and latitude.</summary>
    [ObservableProperty]
    private bool _treatAsGeographic;

    /// <summary>Whether the columns drawn are two numbers and not a spatial one.</summary>
    [ObservableProperty]
    private bool _usesCoordinates;

    /// <summary>Whether there are shapes in both layers.</summary>
    [ObservableProperty]
    private bool _hasLayers;

    /// <summary>Whether there are shapes without reference system.</summary>
    [ObservableProperty]
    private bool _hasUnknownSystem;

    /// <summary>The shapes of the layer shown.</summary>
    [ObservableProperty]
    private IReadOnlyList<MapShape> _shapes = [];

    /// <summary>Whether the layer shown has longitude and latitude, and so the country outlines.</summary>
    [ObservableProperty]
    private bool _isGeographic = true;

    /// <summary>What was drawn and what was left out.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Whether something was left out, simplified or not placed on the map.</summary>
    [ObservableProperty]
    private bool _hasCaveats;

    /// <summary>What is being done.</summary>
    [ObservableProperty]
    private string _progress = string.Empty;

    /// <summary>Whether shapes are being read or reprojected.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The row of the shape selected.</summary>
    public ResultRowViewModel? SelectedRow
    {
        get => _grid.SelectedRow;
        set => _grid.SelectedRow = value;
    }

    /// <summary>The work of the last refresh.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    internal void RaiseSelection() => OnPropertyChanged(nameof(SelectedRow));

    /// <summary>Whether the rows have something a map can draw.</summary>
    internal static bool CanMap(IReadOnlyList<string> columns, IReadOnlyList<ResultRowViewModel> rows) =>
        SpatialColumns(columns, rows).Count > 0 || NumericColumns(columns, rows).Count > 1;

    /// <summary>Reads the rows again and draws them.</summary>
    internal void Refresh()
    {
        ChooseColumns();
        Draw();
    }

    partial void OnColumnChanged(ChoiceItem? value) => Redraw();

    partial void OnLatitudeChanged(ChoiceItem? value) => Redraw();

    partial void OnLongitudeChanged(ChoiceItem? value) => Redraw();

    partial void OnTreatAsGeographicChanged(bool value) => Redraw();

    partial void OnLayerChanged(ChoiceItem value) => ShowLayer();

    private void Redraw()
    {
        if (!_choosing)
        {
            Draw();
        }
    }

    [RelayCommand]
    private void Cancel() => _run?.Cancel();

    private void ChooseColumns()
    {
        _choosing = true;
        try
        {
            var spatial = SpatialColumns(_grid.Columns, _grid.Rows);
            UsesCoordinates = spatial.Count == 0;
            var available = UsesCoordinates ? NumericColumns(_grid.Columns, _grid.Rows) : spatial;
            var choices = available.Select(i => new ChoiceItem(i.ToString(CultureInfo.InvariantCulture), _grid.Columns[i])).ToList();
            var (column, latitude, longitude) = (Column?.Label, Latitude?.Label, Longitude?.Label);
            Columns.Clear();
            foreach (var choice in choices)
            {
                Columns.Add(choice);
            }

            Column = UsesCoordinates ? null : Keep(column) ?? choices.FirstOrDefault();
            Latitude = UsesCoordinates ? Keep(latitude) ?? Hint(["latitude", "lat"]) ?? choices.FirstOrDefault() : null;
            Longitude = UsesCoordinates ? Keep(longitude) ?? Hint(["longitude", "long", "lon", "lng"]) ?? choices.Skip(1).FirstOrDefault() : null;
        }
        finally
        {
            _choosing = false;
        }

        ChoiceItem? Keep(string? name) => Columns.FirstOrDefault(c => c.Label == name);

        ChoiceItem? Hint(string[] names) => names
            .Select(n => Columns.FirstOrDefault(c => c.Label.Split('_', ' ', '.').Contains(n, StringComparer.OrdinalIgnoreCase))
                ?? Columns.FirstOrDefault(c => c.Label.StartsWith(n, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(c => c is not null);
    }

    private void Draw()
    {
        _run?.Cancel();
        var run = _run = new CancellationTokenSource();
        Loading = DrawAsync(run);
    }

    private async Task DrawAsync(CancellationTokenSource run)
    {
        // What the work needs is copied here: it runs off the UI thread.
        var rows = _grid.Rows;
        var column = Index(Column);
        var latitude = Index(Latitude);
        var longitude = Index(Longitude);
        var treatAsGeographic = TreatAsGeographic;
        var reprojector = _grid.Reprojector;
        _geographic = [];
        _plane = [];
        Summary = string.Empty;
        HasCaveats = false;
        ShowLayer();
        IsBusy = true;
        Progress = Strings.Format(Strings.MapReading, 0, rows.Count);
        var progress = new Progress<int>(read =>
        {
            if (ReferenceEquals(run, _run) && IsBusy)
            {
                Progress = Strings.Format(Strings.MapReading, read, rows.Count);
            }
        });
        try
        {
            var read = await Task.Run(() => Read(rows, column, latitude, longitude, treatAsGeographic, reprojector is not null, progress, run.Token), run.Token);
            if (!ReferenceEquals(run, _run))
            {
                return;
            }

            _geographic = [.. read.Geographic];
            _plane = [.. read.Plane];
            HasUnknownSystem = read.HasUnknownSystem;
            Publish();
            var notes = new List<string>(read.Notes());
            await ReprojectAsync(run, reprojector, read.Pending, notes);
            if (ReferenceEquals(run, _run))
            {
                Describe(notes);
            }
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(run, _run))
            {
                Describe([Strings.MapCancelled]);
            }
        }
        finally
        {
            if (ReferenceEquals(run, _run))
            {
                IsBusy = false;
                Progress = string.Empty;
            }
        }
    }

    private async Task ReprojectAsync(CancellationTokenSource run, ShapeReprojector? reprojector, List<Pending> pending, List<string> notes)
    {
        var done = 0;
        foreach (var group in pending.GroupBy(p => p.Value.Srid))
        {
            var items = group.ToList();
            var placed = 0;
            string? failure = null;
            foreach (var batch in items.Chunk(ReprojectionBatch))
            {
                run.Token.ThrowIfCancellationRequested();
                Progress = Strings.Format(Strings.MapReprojecting, done, pending.Count);
                var result = reprojector is null
                    ? null
                    : await reprojector(group.Key, [.. batch.Select(p => p.Value.Wkb)], run.Token);
                if (!ReferenceEquals(run, _run))
                {
                    return;
                }

                done += batch.Length;
                if (result is { IsCancelled: true })
                {
                    throw new OperationCanceledException(run.Token);
                }

                var geographic = new List<MapShape>(_geographic);
                var plane = new List<MapShape>(_plane);
                for (var i = 0; i < batch.Length; i++)
                {
                    var bytes = result is { IsSuccess: true } && i < result.Value.Count ? result.Value[i] : null;
                    if (bytes is not null && Wkb.TryRead(bytes) is { } shape && IsFinite(shape.Geometry))
                    {
                        geographic.Add(new MapShape(batch[i].Row, shape.Geometry));
                        placed++;
                    }
                    else
                    {
                        // Without reprojection the shape still shows, on the plane and with the reason (ADR-MDA-079).
                        plane.Add(new MapShape(batch[i].Row, batch[i].Geometry));
                        failure ??= result is { IsSuccess: false } ? ErrorTexts.Describe(result.Error?.Code, result.Error?.Message) : Strings.MapUnknownSystem;
                    }
                }

                _geographic = geographic;
                _plane = plane;
                Publish();
            }

            if (placed > 0)
            {
                notes.Add(Strings.Format(Strings.MapReprojected, placed, group.Key));
            }

            if (failure is not null)
            {
                notes.Add(Strings.Format(Strings.MapNoReprojection, group.Key, failure));
            }
        }
    }

    private void Publish()
    {
        HasLayers = _geographic.Count > 0 && _plane.Count > 0;
        if (!HasLayers)
        {
            // The only layer with shapes is shown; assigning it calls ShowLayer again, which is harmless.
            Layer = Layers[_geographic.Count == 0 && _plane.Count > 0 ? 1 : 0];
        }

        ShowLayer();
    }

    private void ShowLayer()
    {
        IsGeographic = Layer?.Value != Plane;
        Shapes = IsGeographic ? _geographic : _plane;
    }

    private void Describe(List<string> notes)
    {
        var drawn = _geographic.Count + _plane.Count;
        HasCaveats = notes.Count > 0;
        if (_plane.Count > 0)
        {
            notes.Add(Strings.MapPlaneNote);
        }

        notes.Insert(0, drawn == 0 ? Strings.MapNothing : Strings.Format(Strings.MapSummary, drawn));
        if (_grid.HasMoreRows)
        {
            notes.Add(Strings.MapLoadedRows);
        }

        Summary = string.Join(" · ", notes);
    }

    private static int Index(ChoiceItem? choice) =>
        choice is null ? -1 : int.Parse(choice.Value, CultureInfo.InvariantCulture);

    private static List<int> SpatialColumns(IReadOnlyList<string> columns, IReadOnlyList<ResultRowViewModel> rows) =>
        [.. Enumerable.Range(0, columns.Count).Where(i => First(rows, i) is SpatialValue)];

    private static List<int> NumericColumns(IReadOnlyList<string> columns, IReadOnlyList<ResultRowViewModel> rows) =>
        [.. Enumerable.Range(0, columns.Count).Where(i => First(rows, i) is double or float or decimal or int or long or short)];

    private static object? First(IReadOnlyList<ResultRowViewModel> rows, int column) =>
        rows.Select(r => r.Raw is { } raw && column < raw.Count ? raw[column] : null).FirstOrDefault(v => v is not null);

    private sealed record Pending(ResultRowViewModel Row, SpatialValue Value, Geometry Geometry);

    private sealed class ReadResult
    {
        public List<MapShape> Geographic { get; } = [];

        public List<MapShape> Plane { get; } = [];

        public List<Pending> Pending { get; } = [];

        public bool HasUnknownSystem { get; set; }

        public int Omitted { get; set; }

        public int Simplified { get; set; }

        public bool Limited { get; set; }

        public bool ExtraDimensions { get; set; }

        public bool Approximate { get; set; }

        public IEnumerable<string> Notes()
        {
            if (Omitted > 0)
            {
                yield return Strings.Format(Strings.MapOmitted, Omitted);
            }

            if (Simplified > 0)
            {
                yield return Strings.Format(Strings.MapSimplified, Simplified);
            }

            if (Limited)
            {
                yield return Strings.Format(Strings.MapLimit, MaxShapes);
            }

            if (ExtraDimensions)
            {
                yield return Strings.MapExtraDimensions;
            }

            if (Approximate)
            {
                yield return Strings.MapApproximate;
            }
        }
    }

    private static ReadResult Read(
        IReadOnlyList<ResultRowViewModel> rows, int column, int latitude, int longitude, bool treatAsGeographic, bool canReproject,
        IProgress<int> progress, CancellationToken cancellationToken)
    {
        var result = new ReadResult();
        var count = 0;
        for (var r = 0; r < rows.Count; r++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (r > 0 && r % ProgressEvery == 0)
            {
                progress.Report(r);
            }

            if (rows[r].Raw is not { } raw)
            {
                continue;
            }

            var coordinates = column < 0;
            object? value = coordinates ? null : raw[column];
            if (coordinates ? latitude < 0 || longitude < 0 || raw[latitude] is null || raw[longitude] is null : value is null)
            {
                continue;
            }

            if (count >= MaxShapes)
            {
                result.Limited = true;
                break;
            }

            if (coordinates)
            {
                if (Number(raw[latitude]) is { } lat && Number(raw[longitude]) is { } lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
                {
                    result.Geographic.Add(new MapShape(rows[r], Geometry.Point(lon, lat)));
                    count++;
                }
                else
                {
                    result.Omitted++;
                }

                continue;
            }

            if (value is not SpatialValue { Shape: { } shape } spatial || shape.Geometry.IsEmpty || !IsFinite(shape.Geometry))
            {
                result.Omitted++;
                continue;
            }

            var geometry = shape.Geometry;
            if (geometry.VertexCount > MaxVerticesPerShape)
            {
                geometry = Simplify(geometry, (geometry.VertexCount / MaxVerticesPerShape) + 1);
                result.Simplified++;
            }

            result.ExtraDimensions |= shape.HasExtraDimensions;
            result.Approximate |= spatial.IsApproximate;
            count++;
            switch (spatial.Srid)
            {
                case Wgs84:
                    result.Geographic.Add(new MapShape(rows[r], geometry));
                    break;
                case 3857 or 900913:
                    result.Geographic.Add(new MapShape(rows[r], geometry.Transform(FromWebMercator)));
                    break;
                case 0:
                    result.HasUnknownSystem = true;
                    (treatAsGeographic ? result.Geographic : result.Plane).Add(new MapShape(rows[r], geometry));
                    break;
                default:
                    if (canReproject)
                    {
                        result.Pending.Add(new Pending(rows[r], spatial, geometry));
                    }
                    else
                    {
                        result.Plane.Add(new MapShape(rows[r], geometry));
                    }

                    break;
            }
        }

        return result;
    }

    private static (double X, double Y) FromWebMercator(double x, double y) =>
        (x / EarthRadius * 180 / Math.PI, ((2 * Math.Atan(Math.Exp(y / EarthRadius))) - (Math.PI / 2)) * 180 / Math.PI);

    private static double? Number(object? value) => value is double or float or decimal or int or long or short
        && Convert.ToDouble(value, CultureInfo.InvariantCulture) is var number && double.IsFinite(number) ? number : null;

    private static bool IsFinite(Geometry geometry) =>
        geometry.Rings.All(r => Array.TrueForAll(r, double.IsFinite)) && geometry.Parts.All(IsFinite);

    // Every n-th vertex of each line and ring, the ends kept.
    private static Geometry Simplify(Geometry geometry, int step)
    {
        double[] Ring(double[] source)
        {
            var points = source.Length / 2;
            if (points <= 4)
            {
                return source;
            }

            var kept = new List<double>((points / step * 2) + 4);
            for (var i = 0; i < points - 1; i += step)
            {
                kept.Add(source[i * 2]);
                kept.Add(source[(i * 2) + 1]);
            }

            kept.Add(source[^2]);
            kept.Add(source[^1]);
            return [.. kept];
        }

        return geometry.Kind switch
        {
            GeometryKind.Point => geometry,
            GeometryKind.LineString => Geometry.Line(Ring(geometry.Rings[0])),
            GeometryKind.Polygon => Geometry.Polygon([.. geometry.Rings.Select(Ring)]),
            _ => Geometry.Many(geometry.Kind, [.. geometry.Parts.Select(p => Simplify(p, step))]),
        };
    }
}
