using System.Globalization;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>Native types as the catalog stores them (<c>RDB$FIELDS</c>), rebuilt as the text of a column definition.</summary>
internal static class FirebirdTypes
{
    /// <summary>Formats a type from the fields of <c>RDB$FIELDS</c>.</summary>
    public static string Format(int fieldType, int? subType, int? precision, int? scale, int? length, int? charLength)
    {
        var sub = subType ?? 0;
        var numeric = sub is 1 or 2 && fieldType is 7 or 8 or 16 or 26;
        if (numeric)
        {
            var digits = precision is > 0 ? precision.Value : fieldType switch { 7 => 4, 8 => 9, 16 => 18, _ => 38 };
            var places = -(scale ?? 0);
            return string.Create(CultureInfo.InvariantCulture, $"{(sub == 1 ? "NUMERIC" : "DECIMAL")}({digits},{places})");
        }

        return fieldType switch
        {
            7 => "SMALLINT",
            8 => "INTEGER",
            16 => "BIGINT",
            26 => "INT128",
            10 => "FLOAT",
            27 => "DOUBLE PRECISION",
            12 => "DATE",
            13 => "TIME",
            35 => "TIMESTAMP",
            28 => "TIME WITH TIME ZONE",
            29 => "TIMESTAMP WITH TIME ZONE",
            14 => Text("CHAR", sub, charLength, length),
            37 => Text("VARCHAR", sub, charLength, length),
            23 => "BOOLEAN",
            24 => "DECFLOAT(16)",
            25 => "DECFLOAT(34)",
            261 => sub == 1 ? "BLOB SUB_TYPE TEXT" : "BLOB SUB_TYPE BINARY",
            _ => string.Create(CultureInfo.InvariantCulture, $"UNKNOWN({fieldType})"),
        };
    }

    private static string Text(string name, int subType, int? charLength, int? length) =>
        string.Create(CultureInfo.InvariantCulture, $"{name}({charLength ?? length}){(subType == 1 ? " CHARACTER SET OCTETS" : string.Empty)}");

    /// <summary>The expression of a default, without the <c>DEFAULT</c> keyword the catalog keeps in front of it.</summary>
    public static string? CleanDefault(string? source)
    {
        var text = source?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text.StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase))
        {
            text = text[7..].Trim();
        }

        return text.Length == 0 || text.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : text;
    }
}
