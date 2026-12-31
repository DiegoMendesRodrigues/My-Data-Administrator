using System.Data.Common;
using System.Globalization;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Values of a catalog row that may be null, whatever width the driver gives them.</summary>
internal static class CatalogValue
{
    public static string? Text(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    public static int? Number(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }
}
