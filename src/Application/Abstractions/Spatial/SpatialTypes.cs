namespace MyDataAdministrator.Application.Abstractions.Spatial;

/// <summary>The type names of spatial columns.</summary>
public static class SpatialTypes
{
    /// <summary>
    /// Whether the type name is a spatial one. The whole name is compared, without schema, modifiers or array suffix, so that a
    /// user type that merely contains one of these words is not caught.
    /// </summary>
    public static bool IsSpatial(string? type)
    {
        if (string.IsNullOrEmpty(type))
        {
            return false;
        }

        var upper = type.ToUpperInvariant();
        var modifiers = upper.IndexOf('(', StringComparison.Ordinal);
        var name = (modifiers < 0 ? upper : upper[..modifiers]).Replace("[]", string.Empty, StringComparison.Ordinal);
        name = name[(name.LastIndexOf('.') + 1)..].Trim(' ', '"');
        return name is "POINT" or "LINESTRING" or "POLYGON" or "MULTIPOINT" or "MULTILINESTRING" or "MULTIPOLYGON"
            or "GEOMETRY" or "GEOGRAPHY" or "GEOMETRYCOLLECTION" or "GEOMCOLLECTION" or "SDO_GEOMETRY" or "ST_GEOMETRY"
            or "POINT_2D" or "LINESTRING_2D" or "POLYGON_2D" or "BOX_2D" or "LINE" or "LSEG" or "BOX" or "PATH" or "CIRCLE";
    }
}
