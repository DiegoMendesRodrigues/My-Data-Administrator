using System.Text.Json;

namespace MyDataAdministrator.Application.Abstractions.Spatial;

/// <summary>
/// GeoJSON geometries (MongoDB). Only a document that is exactly a geometry ("type" and "coordinates" or "geometries") is read, so
/// that an ordinary document with a "type" field stays a document. The coordinates are longitude and latitude (SRID 4326).
/// </summary>
public static class GeoJson
{
    private const int MaxDepth = 8;

    /// <summary>The shape of a GeoJSON geometry, or <c>null</c> when the text is something else.</summary>
    public static Geometry? TryRead(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var budget = Wkb.MaxVertices;
            return Read(document.RootElement, 0, ref budget);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static Geometry? Read(JsonElement element, int depth, ref int budget)
    {
        if (depth > MaxDepth || element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var name = type.GetString();
        var member = name == "GeometryCollection" ? "geometries" : "coordinates";
        if (!element.TryGetProperty(member, out var content) || content.ValueKind != JsonValueKind.Array
            || element.EnumerateObject().Any(p => p.Name != "type" && p.Name != member))
        {
            return null;
        }

        switch (name)
        {
            case "Point":
                return Position(content, ref budget) is { } at ? Geometry.Point(at.X, at.Y) : null;
            case "LineString":
                return Ring(content, ref budget) is { } line ? Geometry.Line(line) : null;
            case "Polygon":
                return Rings(content, ref budget) is { } rings ? Geometry.Polygon(rings) : null;
            case "MultiPoint" or "MultiLineString" or "MultiPolygon" or "GeometryCollection":
                var parts = new List<Geometry>();
                foreach (var item in content.EnumerateArray())
                {
                    Geometry? part = null;
                    if (name == "MultiPoint")
                    {
                        part = Position(item, ref budget) is { } point ? Geometry.Point(point.X, point.Y) : null;
                    }
                    else if (name == "MultiLineString")
                    {
                        part = Ring(item, ref budget) is { } member1 ? Geometry.Line(member1) : null;
                    }
                    else if (name == "MultiPolygon")
                    {
                        part = Rings(item, ref budget) is { } member2 ? Geometry.Polygon(member2) : null;
                    }
                    else
                    {
                        part = Read(item, depth + 1, ref budget);
                    }

                    if (part is null)
                    {
                        return null;
                    }

                    parts.Add(part);
                }

                var kind = name switch
                {
                    "MultiPoint" => GeometryKind.MultiPoint,
                    "MultiLineString" => GeometryKind.MultiLineString,
                    "MultiPolygon" => GeometryKind.MultiPolygon,
                    _ => GeometryKind.Collection,
                };
                return Geometry.Many(kind, parts);
            default:
                return null;
        }
    }

    private static (double X, double Y)? Position(JsonElement element, ref int budget)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() < 2 || --budget < 0
            || element[0].ValueKind != JsonValueKind.Number || element[1].ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return (element[0].GetDouble(), element[1].GetDouble());
    }

    private static double[]? Ring(JsonElement element, ref int budget)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > budget)
        {
            return null;
        }

        var ring = new double[element.GetArrayLength() * 2];
        var i = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (Position(item, ref budget) is not { } at)
            {
                return null;
            }

            ring[i++] = at.X;
            ring[i++] = at.Y;
        }

        return ring;
    }

    private static List<double[]>? Rings(JsonElement element, ref int budget)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var rings = new List<double[]>();
        foreach (var item in element.EnumerateArray())
        {
            if (Ring(item, ref budget) is not { } ring)
            {
                return null;
            }

            rings.Add(ring);
        }

        return rings;
    }
}
