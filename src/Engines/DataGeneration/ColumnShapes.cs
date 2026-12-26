using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.DataGeneration;

/// <summary>What kind of value a column takes, as far as generating it goes.</summary>
internal enum ValueKind
{
    Unknown,
    Integer,
    Decimal,
    Double,
    Text,
    Boolean,
    Date,
    DateTime,
    DateTimeOffset,
    Time,
    Year,
    Guid,
    Binary,
    Json,
    Enum,
}

/// <summary>Reads a column as the generator needs it: kind, limits of numbers and texts, capacity of a unique column.</summary>
internal static class ColumnShapes
{
    // Longest text written when the column has no limit.
    private const int DefaultLength = 200;

    public static ValueKind KindOf(string dialect, SchemaColumn column)
    {
        var native = column.NativeType.Trim().ToLowerInvariant();
        if (native.StartsWith("enum(", StringComparison.Ordinal))
        {
            return ValueKind.Enum;
        }

        if (native.StartsWith("tinyint(1)", StringComparison.Ordinal))
        {
            return ValueKind.Boolean;
        }

        var name = BaseName(native);
        switch (name)
        {
            // PostgreSQL refuses a text parameter in a JSON column, so it has no generator there.
            case "json" or "jsonb":
                return dialect == "postgresql" ? ValueKind.Unknown : ValueKind.Json;
            case "time" or "time without time zone":
                return ValueKind.Time;
            case "year":
                return ValueKind.Year;
            case "money" or "smallmoney":
                return ValueKind.Decimal;
            case "date" when dialect == "oracle":
                return ValueKind.DateTime;
        }

        // SQLite keeps anything in a column declared without a type.
        if (native.Length == 0)
        {
            return dialect == "sqlite" ? ValueKind.Text : ValueKind.Unknown;
        }

        return column.PortableType switch
        {
            AdminColumnType.Integer or AdminColumnType.BigInteger => ValueKind.Integer,
            AdminColumnType.Decimal => ValueKind.Decimal,
            AdminColumnType.Double => ValueKind.Double,
            AdminColumnType.Text => ValueKind.Text,
            AdminColumnType.Boolean => ValueKind.Boolean,
            AdminColumnType.Date => ValueKind.Date,
            AdminColumnType.DateTime => ValueKind.DateTime,
            AdminColumnType.DateTimeOffset => ValueKind.DateTimeOffset,
            AdminColumnType.Guid => ValueKind.Guid,
            AdminColumnType.Binary => ValueKind.Binary,
            _ => ValueKind.Unknown,
        };
    }

    public static string BaseName(string native)
    {
        var text = native.Trim().ToLowerInvariant();
        var open = text.IndexOf('(', StringComparison.Ordinal);
        if (open >= 0)
        {
            var close = text.IndexOf(')', open);
            text = close < 0 ? text[..open] : text[..open] + text[(close + 1)..];
        }

        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Replace(" unsigned", string.Empty, StringComparison.Ordinal);
    }

    public static int MaxLength(SchemaColumn column) => column.Length is > 0 and < DefaultLength ? column.Length.Value : DefaultLength;

    /// <summary>The largest whole number the column holds.</summary>
    public static long MaxInteger(string dialect, SchemaColumn column)
    {
        var name = BaseName(column.NativeType);
        if (column.PortableType == AdminColumnType.Decimal)
        {
            var digits = Math.Clamp((column.Precision ?? 18) - (column.Scale ?? 0), 0, 18);
            return (long)Math.Pow(10, digits) - 1;
        }

        return name switch
        {
            "tinyint" => dialect == "sqlserver" ? byte.MaxValue : sbyte.MaxValue,
            "smallint" or "int2" or "smallserial" => short.MaxValue,
            "mediumint" => 8_388_607,
            "year" => 2155,
            _ => column.PortableType == AdminColumnType.BigInteger || (dialect == "sqlite" && name is "integer" or "int") ? long.MaxValue : int.MaxValue,
        };
    }

    /// <summary>The values an enumerated type accepts.</summary>
    public static IReadOnlyList<string> EnumValues(string native)
    {
        var open = native.IndexOf('(', StringComparison.Ordinal);
        var close = native.LastIndexOf(')');
        if (open < 0 || close <= open)
        {
            return [];
        }

        return [.. native[(open + 1)..close].Split("','", StringSplitOptions.None).Select(v => v.Trim().Trim('\'').Replace("''", "'", StringComparison.Ordinal))];
    }

    /// <summary>How many different values a unique column can still take, when rows are numbered from <paramref name="first"/>.</summary>
    public static long UniqueCapacity(string dialect, SchemaColumn column, long first) => KindOf(dialect, column) switch
    {
        ValueKind.Boolean => Math.Max(0, 2 - (first - 1)),
        ValueKind.Enum => Math.Max(0, EnumValues(column.NativeType).Count - (first - 1)),
        ValueKind.Integer or ValueKind.Decimal or ValueKind.Year => Math.Max(0, MaxInteger(dialect, column) - first + 1),
        ValueKind.Text => MaxLength(column) >= 13 ? long.MaxValue : Math.Max(0, (long)Math.Pow(36, MaxLength(column)) - first),
        ValueKind.Date => 700_000,
        ValueKind.Time => 86_400,
        _ => long.MaxValue,
    };
}
