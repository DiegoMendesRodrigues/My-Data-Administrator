using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace MyDataAdministrator.Application.Abstractions.Spatial;

/// <summary>What the reader found besides the shape.</summary>
/// <param name="Geometry">The shape.</param>
/// <param name="Srid">The reference system written in the value (EWKB), or <c>null</c>.</param>
/// <param name="HasExtraDimensions">Whether Z or M values were there and were ignored.</param>
public sealed record WkbShape(Geometry Geometry, int? Srid, bool HasExtraDimensions);

/// <summary>
/// Well-known binary: the OGC form, the ISO form with Z and M, and the EWKB of PostGIS. The bytes are not trusted: every count is
/// checked against what is left, the nesting and the vertices are limited, and a shape that does not read is reported as
/// unreadable, never as an exception. Curves, surfaces and other types are not read.
/// </summary>
public static class Wkb
{
    /// <summary>Most coordinate pairs of one value.</summary>
    public const int MaxVertices = 500_000;

    private const int MaxDepth = 8;
    private const uint ZFlag = 0x8000_0000;
    private const uint MFlag = 0x4000_0000;
    private const uint SridFlag = 0x2000_0000;

    /// <summary>Reads <paramref name="data"/> whole; trailing bytes make it unreadable.</summary>
    public static WkbShape? TryRead(ReadOnlySpan<byte> data)
    {
        var reader = new Reader(data);
        var geometry = reader.Read(0);
        return geometry is null || reader.Remaining != 0 ? null : new WkbShape(geometry, reader.Srid, reader.HasExtra);
    }

    /// <summary>Writes the shape as little-endian OGC binary, without reference system.</summary>
    public static byte[] Write(Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        Write(writer, geometry);
        writer.Flush();
        return stream.ToArray();
    }

    private static void Write(BinaryWriter writer, Geometry geometry)
    {
        writer.Write((byte)1);
        writer.Write((uint)geometry.Kind);
        switch (geometry.Kind)
        {
            case GeometryKind.Point:
                var point = geometry.Rings.Count > 0 ? geometry.Rings[0] : [];
                writer.Write(point.Length >= 2 ? point[0] : double.NaN);
                writer.Write(point.Length >= 2 ? point[1] : double.NaN);
                break;
            case GeometryKind.LineString:
                WriteRing(writer, geometry.Rings.Count > 0 ? geometry.Rings[0] : []);
                break;
            case GeometryKind.Polygon:
                writer.Write(geometry.Rings.Count);
                foreach (var ring in geometry.Rings)
                {
                    WriteRing(writer, ring);
                }

                break;
            default:
                writer.Write(geometry.Parts.Count);
                foreach (var part in geometry.Parts)
                {
                    Write(writer, part);
                }

                break;
        }
    }

    private static void WriteRing(BinaryWriter writer, double[] ring)
    {
        writer.Write(ring.Length / 2);
        foreach (var value in ring)
        {
            writer.Write(value);
        }
    }

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;
        private int _vertices;

        public int? Srid { get; private set; }

        public bool HasExtra { get; private set; }

        public readonly int Remaining => _data.Length - _position;

        public Geometry? Read(int depth)
        {
            if (depth > MaxDepth || Remaining < 5)
            {
                return null;
            }

            var order = _data[_position++];
            if (order > 1)
            {
                return null;
            }

            var little = order == 1;
            var type = UInt32(little);
            var dimensions = 2;
            if ((type & SridFlag) != 0)
            {
                if (Remaining < 4)
                {
                    return null;
                }

                var srid = (int)UInt32(little);
                Srid ??= srid;
            }

            dimensions += ((type & ZFlag) != 0 ? 1 : 0) + ((type & MFlag) != 0 ? 1 : 0);
            type &= 0x1FFF_FFFF;

            // ISO form: 1000 is Z, 2000 is M, 3000 is both.
            if (type >= 1000)
            {
                dimensions = 2 + ((type / 1000) switch { 1 or 2 => 1, 3 => 2, _ => 10 });
                type %= 1000;
            }

            if (dimensions > 4)
            {
                return null;
            }

            HasExtra |= dimensions > 2;
            switch (type)
            {
                case 1:
                    if (Remaining < dimensions * 8)
                    {
                        return null;
                    }

                    var x = Double(little);
                    var y = Double(little);
                    _position += (dimensions - 2) * 8;
                    _vertices++;
                    return Geometry.Point(x, y);
                case 2:
                    return Ring(little, dimensions) is { } line ? Geometry.Line(line) : null;
                case 3:
                    if (Count(little, 4) is not { } ringCount)
                    {
                        return null;
                    }

                    var rings = new List<double[]>(Math.Min(ringCount, 1024));
                    for (var i = 0; i < ringCount; i++)
                    {
                        if (Ring(little, dimensions) is not { } ring)
                        {
                            return null;
                        }

                        rings.Add(ring);
                    }

                    return Geometry.Polygon(rings);
                case 4 or 5 or 6 or 7:
                    // Each member has at least its byte order and type.
                    if (Count(little, 5) is not { } partCount)
                    {
                        return null;
                    }

                    var parts = new List<Geometry>(Math.Min(partCount, 1024));
                    for (var i = 0; i < partCount; i++)
                    {
                        var part = Read(depth + 1);
                        if (part is null || (type != 7 && (uint)part.Kind != type - 3))
                        {
                            return null;
                        }

                        parts.Add(part);
                    }

                    return Geometry.Many((GeometryKind)type, parts);
                default:
                    return null;
            }
        }

        private int? Count(bool little, int smallest)
        {
            if (Remaining < 4)
            {
                return null;
            }

            var count = UInt32(little);
            return count > (uint)(Remaining / smallest) || count > MaxVertices ? null : (int)count;
        }

        private double[]? Ring(bool little, int dimensions)
        {
            if (Count(little, dimensions * 8) is not { } count || (_vertices += count) > MaxVertices)
            {
                return null;
            }

            var ring = new double[count * 2];
            for (var i = 0; i < count; i++)
            {
                ring[i * 2] = Double(little);
                ring[i * 2 + 1] = Double(little);
                _position += (dimensions - 2) * 8;
            }

            return ring;
        }

        private uint UInt32(bool little)
        {
            var slice = _data.Slice(_position, 4);
            _position += 4;
            return little ? BinaryPrimitives.ReadUInt32LittleEndian(slice) : BinaryPrimitives.ReadUInt32BigEndian(slice);
        }

        private double Double(bool little)
        {
            var slice = _data.Slice(_position, 8);
            _position += 8;
            return little ? BinaryPrimitives.ReadDoubleLittleEndian(slice) : BinaryPrimitives.ReadDoubleBigEndian(slice);
        }
    }
}

/// <summary>Well-known text of a shape, culture invariant.</summary>
public static class Wkt
{
    /// <summary>The text of <paramref name="geometry"/>, cut with "…" after <paramref name="maxLength"/> characters.</summary>
    public static string Write(Geometry geometry, int maxLength = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var text = new StringBuilder();
        Append(text, geometry, maxLength, named: true);
        return text.Length > maxLength ? text.ToString(0, maxLength) + "…" : text.ToString();
    }

    private static void Append(StringBuilder text, Geometry geometry, int maxLength, bool named)
    {
        if (text.Length > maxLength)
        {
            return;
        }

        if (named)
        {
            text.Append(geometry.Kind == GeometryKind.Collection ? "GEOMETRYCOLLECTION" : geometry.Kind.ToString().ToUpperInvariant());
        }

        if (geometry.IsEmpty)
        {
            text.Append(named ? " EMPTY" : "EMPTY");
            return;
        }

        text.Append('(');
        switch (geometry.Kind)
        {
            case GeometryKind.Point or GeometryKind.LineString:
                Ring(text, geometry.Rings[0], maxLength);
                break;
            case GeometryKind.Polygon:
                for (var i = 0; i < geometry.Rings.Count && text.Length <= maxLength; i++)
                {
                    text.Append(i > 0 ? ",(" : "(");
                    Ring(text, geometry.Rings[i], maxLength);
                    text.Append(')');
                }

                break;
            default:
                for (var i = 0; i < geometry.Parts.Count && text.Length <= maxLength; i++)
                {
                    text.Append(i > 0 ? "," : string.Empty);
                    var part = geometry.Parts[i];
                    Append(text, part, maxLength, geometry.Kind == GeometryKind.Collection);
                }

                break;
        }

        text.Append(')');
    }

    private static void Ring(StringBuilder text, double[] ring, int maxLength)
    {
        for (var i = 0; i + 1 < ring.Length && text.Length <= maxLength; i += 2)
        {
            text.Append(i > 0 ? "," : string.Empty)
                .Append(ring[i].ToString("R", CultureInfo.InvariantCulture))
                .Append(' ')
                .Append(ring[i + 1].ToString("R", CultureInfo.InvariantCulture));
        }
    }
}
