using System.Buffers.Binary;
using MyDataAdministrator.Application.Abstractions.Spatial;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>
/// The binary form of <c>geometry</c> and <c>geography</c> ([MS-SSCLRT] 2.1), read without <c>Microsoft.SqlServer.Types</c> and
/// without another package (ADR-MDA-079). <c>geography</c> stores latitude before longitude, so the pair is swapped. Curves and
/// <c>FullGlobe</c> are not read, and every count is checked against the bytes.
/// </summary>
internal static class SqlServerSpatial
{
    private const byte HasZ = 0x01;
    private const byte HasM = 0x02;
    private const byte SinglePoint = 0x08;
    private const byte SingleSegment = 0x10;
    private const int MaxDepth = 8;

    /// <summary>The value in well-known binary, or <c>null</c> when it is of a type that is not read or malformed.</summary>
    public static SpatialValue? Read(ReadOnlySpan<byte> data, bool geography)
    {
        if (data.Length < 6)
        {
            return null;
        }

        var srid = BinaryPrimitives.ReadInt32LittleEndian(data);
        var version = data[4];
        var flags = data[5];
        if (version is not (1 or 2))
        {
            return null;
        }

        var position = 6;
        int points;
        if ((flags & SinglePoint) != 0)
        {
            points = 1;
        }
        else if ((flags & SingleSegment) != 0)
        {
            points = 2;
        }
        else if (!TryCount(data, ref position, 16, out points))
        {
            return null;
        }

        if (points > Wkb.MaxVertices || data.Length - position < (long)points * 16)
        {
            return null;
        }

        var coordinates = new double[points * 2];
        for (var i = 0; i < points; i++)
        {
            var first = BinaryPrimitives.ReadDoubleLittleEndian(data[position..]);
            var second = BinaryPrimitives.ReadDoubleLittleEndian(data[(position + 8)..]);
            (coordinates[i * 2], coordinates[i * 2 + 1]) = geography ? (second, first) : (first, second);
            position += 16;
        }

        var extra = ((flags & HasZ) != 0 ? 1 : 0) + ((flags & HasM) != 0 ? 1 : 0);
        position += extra * points * 8;

        Geometry geometry;
        if ((flags & SinglePoint) != 0)
        {
            geometry = Geometry.Point(coordinates[0], coordinates[1]);
        }
        else if ((flags & SingleSegment) != 0)
        {
            geometry = Geometry.Line(coordinates);
        }
        else
        {
            if (!TryCount(data, ref position, 5, out var figureCount))
            {
                return null;
            }

            var figures = new int[figureCount + 1];
            for (var i = 0; i < figureCount; i++)
            {
                figures[i] = BinaryPrimitives.ReadInt32LittleEndian(data[(position + 1)..]);
                position += 5;
            }

            figures[figureCount] = points;
            for (var i = 0; i < figureCount; i++)
            {
                if (figures[i] < 0 || figures[i] > figures[i + 1])
                {
                    return null;
                }
            }

            if (!TryCount(data, ref position, 9, out var shapeCount) || shapeCount == 0)
            {
                return null;
            }

            var shapes = new (int Parent, int Figure, byte Type)[shapeCount];
            for (var i = 0; i < shapeCount; i++)
            {
                shapes[i] = (BinaryPrimitives.ReadInt32LittleEndian(data[position..]), BinaryPrimitives.ReadInt32LittleEndian(data[(position + 4)..]), data[position + 8]);
                position += 9;
            }

            // Indexed once: a crafted or very large collection must not be searched again for every member.
            var children = Enumerable.Range(1, shapes.Length - 1).Where(i => shapes[i].Parent >= 0 && shapes[i].Parent < i)
                .ToLookup(i => shapes[i].Parent);
            var ends = new int[shapeCount];
            for (int i = shapeCount - 1, next = figureCount; i >= 0; i--)
            {
                ends[i] = next;
                next = shapes[i].Figure >= 0 ? shapes[i].Figure : next;
            }

            if (Build(0, shapes, figures, coordinates, children, ends, 0) is not { } built)
            {
                return null;
            }

            geometry = built;
        }

        return new SpatialValue(srid, Wkb.Write(geometry));
    }

    private static bool TryCount(ReadOnlySpan<byte> data, ref int position, int smallest, out int count)
    {
        count = 0;
        if (data.Length - position < 4)
        {
            return false;
        }

        count = BinaryPrimitives.ReadInt32LittleEndian(data[position..]);
        position += 4;
        return count >= 0 && count <= (data.Length - position) / smallest;
    }

    private static Geometry? Build(
        int index, (int Parent, int Figure, byte Type)[] shapes, int[] figures, double[] coordinates,
        ILookup<int, int> children, int[] ends, int depth)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        var (_, figure, type) = shapes[index];
        var figureCount = figures.Length - 1;
        if (type is 1 or 2 or 3)
        {
            // The figures of a leaf shape end where the next shape with figures starts.
            var end = ends[index];
            var rings = new List<double[]>();
            for (var i = Math.Max(0, figure); figure >= 0 && i < end && i < figureCount; i++)
            {
                rings.Add(coordinates[(figures[i] * 2)..(figures[i + 1] * 2)]);
            }

            return type switch
            {
                1 => rings is [{ Length: >= 2 } point, ..] ? Geometry.Point(point[0], point[1]) : Geometry.Point(double.NaN, double.NaN),
                2 => Geometry.Line(rings.Count > 0 ? rings[0] : []),
                _ => Geometry.Polygon(rings),
            };
        }

        if (type is < 4 or > 7)
        {
            return null;
        }

        var parts = new List<Geometry>();
        foreach (var i in children[index])
        {
            if (Build(i, shapes, figures, coordinates, children, ends, depth + 1) is not { } part)
            {
                return null;
            }

            parts.Add(part);
        }

        return Geometry.Many((GeometryKind)type, parts);
    }
}
