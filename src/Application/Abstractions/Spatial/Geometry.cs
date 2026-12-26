namespace MyDataAdministrator.Application.Abstractions.Spatial;

/// <summary>Kind of a shape; the numbers are those of the well-known binary format.</summary>
public enum GeometryKind
{
    /// <summary>One position.</summary>
    Point = 1,

    /// <summary>A line.</summary>
    LineString = 2,

    /// <summary>An area: the first ring is the outline, the others are holes.</summary>
    Polygon = 3,

    /// <summary>Several points.</summary>
    MultiPoint = 4,

    /// <summary>Several lines.</summary>
    MultiLineString = 5,

    /// <summary>Several areas.</summary>
    MultiPolygon = 6,

    /// <summary>Shapes of any kind.</summary>
    Collection = 7,
}

/// <summary>
/// A shape in plane coordinates (x, y interleaved in each ring). Points and lines use one ring; a polygon one per ring; the
/// multiple kinds and collections use <see cref="Parts"/>. Z and M are not kept.
/// </summary>
public sealed class Geometry
{
    private static readonly double[][] NoRings = [];
    private static readonly Geometry[] NoParts = [];

    private Geometry(GeometryKind kind, IReadOnlyList<double[]> rings, IReadOnlyList<Geometry> parts)
    {
        Kind = kind;
        Rings = rings;
        Parts = parts;
    }

    /// <summary>Kind of the shape.</summary>
    public GeometryKind Kind { get; }

    /// <summary>Coordinates of a point or line (one ring) or of the rings of a polygon.</summary>
    public IReadOnlyList<double[]> Rings { get; }

    /// <summary>Members of a multiple shape or collection.</summary>
    public IReadOnlyList<Geometry> Parts { get; }

    /// <summary>A point; NaN coordinates are an empty point.</summary>
    public static Geometry Point(double x, double y) => new(GeometryKind.Point, [double.IsNaN(x) ? [] : [x, y]], NoParts);

    /// <summary>A line with interleaved coordinates.</summary>
    public static Geometry Line(double[] coordinates) => new(GeometryKind.LineString, [coordinates], NoParts);

    /// <summary>A polygon from its rings.</summary>
    public static Geometry Polygon(IReadOnlyList<double[]> rings) => new(GeometryKind.Polygon, rings, NoParts);

    /// <summary>A multiple shape or a collection.</summary>
    public static Geometry Many(GeometryKind kind, IReadOnlyList<Geometry> parts) => new(kind, NoRings, parts);

    /// <summary>Whether there is no coordinate at all.</summary>
    public bool IsEmpty => Rings.All(r => r.Length == 0) && Parts.All(p => p.IsEmpty);

    /// <summary>Number of coordinate pairs in the whole shape.</summary>
    public int VertexCount => Rings.Sum(r => r.Length / 2) + Parts.Sum(p => p.VertexCount);

    /// <summary>Every coordinate pair of the shape.</summary>
    public IEnumerable<(double X, double Y)> Vertices()
    {
        foreach (var ring in Rings)
        {
            for (var i = 0; i + 1 < ring.Length; i += 2)
            {
                yield return (ring[i], ring[i + 1]);
            }
        }

        foreach (var part in Parts)
        {
            foreach (var vertex in part.Vertices())
            {
                yield return vertex;
            }
        }
    }

    /// <summary>The same shape with each pair changed by <paramref name="map"/>.</summary>
    public Geometry Transform(Func<double, double, (double X, double Y)> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        double[] Ring(double[] source)
        {
            var target = new double[source.Length];
            for (var i = 0; i + 1 < source.Length; i += 2)
            {
                (target[i], target[i + 1]) = map(source[i], source[i + 1]);
            }

            return target;
        }

        return new Geometry(Kind, [.. Rings.Select(Ring)], [.. Parts.Select(p => p.Transform(map))]);
    }
}
