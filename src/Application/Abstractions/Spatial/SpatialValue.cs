using System.Globalization;

namespace MyDataAdministrator.Application.Abstractions.Spatial;

/// <summary>
/// A spatial cell as a connector gives it (RF-MDA-038, ADR-MDA-079): the reference system and the well-known binary. Read only:
/// it is never edited, copied to another database or compared. Its text is the WKT, preceded by the SRID when there is one.
/// </summary>
public sealed class SpatialValue
{
    private WkbShape? _shape;
    private bool _read;

    /// <summary>Creates the value; an SRID written inside the bytes (EWKB) wins over <paramref name="srid"/> when this is 0.</summary>
    public SpatialValue(int srid, byte[] wkb)
    {
        ArgumentNullException.ThrowIfNull(wkb);
        Wkb = wkb;
        Srid = srid > 0 ? srid : EmbeddedSrid(wkb);
    }

    /// <summary>Reference system, 0 when unknown.</summary>
    public int Srid { get; }

    /// <summary>Well-known binary (or EWKB) as read.</summary>
    public byte[] Wkb { get; }

    /// <summary>
    /// The text the server uses for a shape that the binary only approximates (a PostgreSQL circle); shown and exported instead of
    /// the approximation, which is only drawn.
    /// </summary>
    public string? NativeText { get; init; }

    /// <summary>Whether the binary approximates the shape.</summary>
    public bool IsApproximate => NativeText is not null;

    /// <summary>The shape, or <c>null</c> when the bytes are malformed or of a type that is not read.</summary>
    public WkbShape? Shape
    {
        get
        {
            if (!_read)
            {
                _shape = Spatial.Wkb.TryRead(Wkb);
                _read = true;
            }

            return _shape;
        }
    }

    /// <summary>The text cut after <paramref name="maxLength"/> characters, for cells.</summary>
    public string ToShortText(int maxLength) => Text(maxLength);

    /// <inheritdoc />
    public override string ToString() => Text(int.MaxValue);

    private string Text(int maxLength)
    {
        if (NativeText is { } native)
        {
            return native;
        }

        var prefix = Srid == 0 ? string.Empty : "SRID=" + Srid.ToString(CultureInfo.InvariantCulture) + ";";
        if (Shape is { } shape)
        {
            return prefix + Wkt.Write(shape.Geometry, maxLength);
        }

        // Nothing is lost: what cannot be read is written as the bytes.
        var shown = Math.Min(Wkb.Length, maxLength / 2);
        return prefix + "0x" + Convert.ToHexString(Wkb.AsSpan(0, shown)) + (shown < Wkb.Length ? "…" : string.Empty);
    }

    private static int EmbeddedSrid(byte[] wkb) =>
        wkb.Length >= 9 && wkb[0] <= 1
        && ((wkb[0] == 1 ? BitConverter.ToUInt32(wkb, 1) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(wkb.AsSpan(1))) & 0x2000_0000) != 0
            ? Math.Max(0, wkb[0] == 1 ? BitConverter.ToInt32(wkb, 5) : System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(wkb.AsSpan(5)))
            : 0;
}
