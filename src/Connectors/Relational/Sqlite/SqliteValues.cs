using System.Buffers.Binary;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Spatial;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>Cells as read. A geometry of a GeoPackage becomes a spatial value (ADR-MDA-079); everything else is as the driver gives it.</summary>
internal static class SqliteValues
{
    public static object? Read(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        var value = reader.GetValue(ordinal);
        return value is byte[] blob && blob.Length >= 8 && blob[0] == (byte)'G' && blob[1] == (byte)'P'
            && SpatialTypes.IsSpatial(reader.GetDataTypeName(ordinal)) && ReadGeoPackage(blob) is { } shape
                ? shape
                : value;
    }

    // GeoPackage binary (OGC 12-128r, 2.1.3): "GP", version, flags, srs_id, an envelope of 0, 32, 48, 48 or 64 bytes and the WKB.
    internal static SpatialValue? ReadGeoPackage(byte[] blob)
    {
        if (blob.Length < 8 || blob[0] != (byte)'G' || blob[1] != (byte)'P')
        {
            return null;
        }

        var flags = blob[3];
        var envelope = ((flags >> 1) & 7) switch { 0 => 0, 1 => 32, 2 or 3 => 48, 4 => 64, _ => -1 };

        // Extended geometries (bit 5) have their own binary, which is not read.
        if (envelope < 0 || (flags & 0x20) != 0 || blob.Length < 8 + envelope)
        {
            return null;
        }

        var srid = (flags & 1) != 0 ? BinaryPrimitives.ReadInt32LittleEndian(blob.AsSpan(4)) : BinaryPrimitives.ReadInt32BigEndian(blob.AsSpan(4));
        var value = new SpatialValue(Math.Max(0, srid), blob[(8 + envelope)..]);
        return value.Shape is null ? null : value;
    }
}
