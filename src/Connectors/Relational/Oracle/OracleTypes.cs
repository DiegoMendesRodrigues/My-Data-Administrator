using System.Globalization;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>Native type names as the catalog stores them, rebuilt as the text of a column definition.</summary>
internal static class OracleTypes
{
    /// <summary>Formats the type of a column of <c>ALL_TAB_COLUMNS</c> (<c>VARCHAR2(50 CHAR)</c>, <c>NUMBER(10,2)</c>, <c>RAW(16)</c>).</summary>
    public static string Format(string dataType, int? dataLength, int? precision, int? scale, int? charLength, string? charUsed)
    {
        ArgumentNullException.ThrowIfNull(dataType);
        switch (dataType)
        {
            case "NUMBER":
                if (precision is null)
                {
                    return scale is { } s && s != 0 ? string.Create(CultureInfo.InvariantCulture, $"NUMBER(*,{s})") : "NUMBER";
                }

                return scale is null or 0
                    ? string.Create(CultureInfo.InvariantCulture, $"NUMBER({precision})")
                    : string.Create(CultureInfo.InvariantCulture, $"NUMBER({precision},{scale})");
            case "VARCHAR2" or "CHAR":
                return charUsed == "C" && charLength is { } chars
                    ? string.Create(CultureInfo.InvariantCulture, $"{dataType}({chars} CHAR)")
                    : string.Create(CultureInfo.InvariantCulture, $"{dataType}({dataLength})");
            case "NVARCHAR2" or "NCHAR":
                return string.Create(CultureInfo.InvariantCulture, $"{dataType}({charLength ?? dataLength})");
            case "RAW":
                return string.Create(CultureInfo.InvariantCulture, $"RAW({dataLength})");
            default:
                return dataType;
        }
    }

    /// <summary>Removes the line breaks and the spaces around a default expression read from the catalog.</summary>
    public static string? CleanDefault(string? text)
    {
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) || value.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : value;
    }
}
