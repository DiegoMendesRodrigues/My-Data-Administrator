using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Spatial;
using NpgsqlTypes;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// Spatial values of PostgreSQL (ADR-MDA-079). PostGIS <c>geometry</c> and <c>geography</c> need no plugin: Npgsql gives the raw
/// binary of a type it does not convert through <c>GetBytes</c>, and the binary form of both is EWKB with the SRID, so the SQL is not
/// changed, whether the table was opened or the query typed. The native geometric types arrive as Npgsql structures and are turned
/// into the same shape, without reference system.
/// </summary>
internal static class PostgreSqlSpatial
{
    private const int CircleSides = 64;

    /// <summary>Whether the column is a PostGIS type; the name may come with the schema of the extension.</summary>
    public static bool IsPostGis(string dataTypeName)
    {
        var name = dataTypeName[(dataTypeName.LastIndexOf('.') + 1)..].Trim('"');
        return name is "geometry" or "geography";
    }

    /// <summary>The raw value of a PostGIS column that is not null.</summary>
    public static SpatialValue Read(DbDataReader reader, int ordinal)
    {
        var length = (int)reader.GetBytes(ordinal, 0, null, 0, 0);
        var bytes = new byte[length];
        reader.GetBytes(ordinal, 0, bytes, 0, length);
        return new SpatialValue(0, bytes);
    }

    /// <summary>A native geometric value as a spatial one; other values stay as they are (an infinite <c>line</c> included).</summary>
    public static object? Convert(object? value) => value switch
    {
        NpgsqlPoint point => Value(Geometry.Point(point.X, point.Y)),
        NpgsqlLSeg segment => Value(Geometry.Line([segment.Start.X, segment.Start.Y, segment.End.X, segment.End.Y])),
        NpgsqlPath path => Value(path.Open ? Geometry.Line(Coordinates(path, close: false)) : Geometry.Polygon([Coordinates(path, close: true)])),
        NpgsqlPolygon polygon => Value(Geometry.Polygon([Coordinates(polygon, close: true)])),
        NpgsqlBox box => Value(Geometry.Polygon([[box.Left, box.Bottom, box.Right, box.Bottom, box.Right, box.Top, box.Left, box.Top, box.Left, box.Bottom]])),
        NpgsqlCircle circle => Circle(circle),
        _ => value,
    };

    private static SpatialValue Value(Geometry geometry) => new(0, Wkb.Write(geometry));

    // Drawn as a polygon; the text stays the one of the server, so nothing is lost in the grid and in the files.
    private static SpatialValue Circle(NpgsqlCircle circle)
    {
        var ring = new double[(CircleSides + 1) * 2];
        for (var i = 0; i <= CircleSides; i++)
        {
            var angle = 2 * Math.PI * (i % CircleSides) / CircleSides;
            ring[i * 2] = circle.X + circle.Radius * Math.Cos(angle);
            ring[i * 2 + 1] = circle.Y + circle.Radius * Math.Sin(angle);
        }

        return new SpatialValue(0, Wkb.Write(Geometry.Polygon([ring]))) { NativeText = circle.ToString() };
    }

    private static double[] Coordinates(IList<NpgsqlPoint> points, bool close)
    {
        var count = points.Count + (close && points.Count > 0 ? 1 : 0);
        var ring = new double[count * 2];
        for (var i = 0; i < count; i++)
        {
            ring[i * 2] = points[i % points.Count].X;
            ring[i * 2 + 1] = points[i % points.Count].Y;
        }

        return ring;
    }
}
