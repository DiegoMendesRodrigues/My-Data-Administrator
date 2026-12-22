using System.Globalization;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>Native types as <c>SYSCAT.COLUMNS</c> stores them, rebuilt as the text of a column definition.</summary>
internal static class Db2Types
{
    /// <summary>Formats a column type: <c>VARCHAR(50)</c>, <c>DECIMAL(10,2)</c>, <c>TIMESTAMP(6)</c>.</summary>
    public static string Format(string typeName, int length, int scale)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        var name = typeName.Trim();
        return name.ToUpperInvariant() switch
        {
            "DECIMAL" or "NUMERIC" => string.Create(CultureInfo.InvariantCulture, $"DECIMAL({length},{scale})"),
            "CHARACTER" or "CHAR" => string.Create(CultureInfo.InvariantCulture, $"CHAR({length})"),
            "VARCHAR" or "GRAPHIC" or "VARGRAPHIC" or "BINARY" or "VARBINARY" =>
                string.Create(CultureInfo.InvariantCulture, $"{name.ToUpperInvariant()}({length})"),
            "TIMESTAMP" => string.Create(CultureInfo.InvariantCulture, $"TIMESTAMP({scale})"),
            "CLOB" or "BLOB" or "DBCLOB" => string.Create(CultureInfo.InvariantCulture, $"{name.ToUpperInvariant()}({length})"),
            _ => name.ToUpperInvariant(),
        };
    }

    /// <summary>The default expression as the catalog keeps it, without the empty cases.</summary>
    public static string? CleanDefault(string? text)
    {
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) || value.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : value;
    }
}
