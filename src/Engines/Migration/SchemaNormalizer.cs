using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>The three answers of a comparison that can fail to be possible.</summary>
internal enum Match
{
    Equal,
    Different,
    Unknown,
}

/// <summary>Normalization that makes the same thing written in different ways compare equal (aliases of types, defaults, expressions).</summary>
internal static partial class SchemaNormalizer
{
    /// <summary>
    /// A table in the default schema of its dialect matches a table without a schema, or in the default one of another dialect. In the
    /// other dialects the same name is a schema like any other: a PostgreSQL schema called <c>main</c> is not <c>public</c>.
    /// </summary>
    public static string Schema(string dialect, string? schema)
    {
        var name = schema?.ToLowerInvariant();
        var isDefault = name is null || name == dialect switch
        {
            "postgresql" => "public",
            "sqlserver" => "dbo",
            "sqlite" or "duckdb" => "main",
            _ => null,
        };
        return isDefault ? string.Empty : name!;
    }

    public static string TableKey(string dialect, string? schema, string name) => Schema(dialect, schema) + "|" + name.ToLowerInvariant();

    /// <summary>A type of the same dialect, without display widths of the integer types and with spaces collapsed.</summary>
    public static string NativeType(string type)
    {
        var text = Spaces().Replace(type.Trim().ToLowerInvariant(), " ");
        text = IntegerWidth().Replace(text, "$1");
        return text;
    }

    public static Match Type(SchemaColumn desired, SchemaColumn current, bool sameDialect)
    {
        if (sameDialect)
        {
            return NativeType(desired.NativeType) == NativeType(current.NativeType) ? Match.Equal : Match.Different;
        }

        if (desired.PortableType is null || current.PortableType is null)
        {
            return Match.Unknown;
        }

        return desired.PortableType == current.PortableType && (desired.Length ?? 0) == (current.Length ?? 0)
            && (desired.Precision ?? 0) == (current.Precision ?? 0) && (desired.Scale ?? 0) == (current.Scale ?? 0)
            ? Match.Equal
            : Match.Different;
    }

    /// <summary>
    /// Whether going from <paramref name="current"/> to <paramref name="desired"/> keeps every value (a wider type). In doubt it does
    /// not: the change is then shown as one that may lose data.
    /// </summary>
    public static bool Widens(SchemaColumn desired, SchemaColumn current)
    {
        if (desired.PortableType is not { } to || current.PortableType is not { } from)
        {
            return false;
        }

        var (toName, toDigits) = NameOf(desired.NativeType);
        var (fromName, fromDigits) = NameOf(current.NativeType);
        if (IntegerRange(fromName, desired: false) is { } values)
        {
            if (IntegerRange(toName, desired: true) is { } range)
            {
                return range.Min <= values.Min && range.Max >= values.Max;
            }

            // The digits of the largest value: 10 for an integer, 19 for a bigint.
            return to == AdminColumnType.Decimal
                && (desired.Precision is not { } digits || digits - (desired.Scale ?? 0) >= values.Max.ToString(CultureInfo.InvariantCulture).Length);
        }

        if (to != from)
        {
            return (from, to) is (AdminColumnType.Date, AdminColumnType.DateTime) or (AdminColumnType.DateTime, AdminColumnType.DateTimeOffset);
        }

        return to switch
        {
            AdminColumnType.Text => FitsLength(desired.Length, current.Length) && Capacity(toName) >= Capacity(fromName)
                && (!fromName.StartsWith('n') || toName.StartsWith('n')),
            AdminColumnType.Binary => FitsLength(desired.Length, current.Length) && Capacity(toName) >= Capacity(fromName),

            // Without a precision a decimal takes any number.
            AdminColumnType.Decimal => desired.Precision is null
                || (current.Precision is { } precision && desired.Precision - (desired.Scale ?? 0) >= precision - (current.Scale ?? 0)
                    && (desired.Scale ?? 0) >= (current.Scale ?? 0)),

            // "float" has 4 bytes in some databases and 8 in others.
            AdminColumnType.Double => toName is "double" or "double precision" or "float8" or "binary_double"
                || fromName is "real" or "float4" or "binary_float",
            AdminColumnType.DateTime or AdminColumnType.DateTimeOffset => toName != "smalldatetime"
                && (toDigits is { } kept ? kept >= (fromDigits ?? 6) : fromDigits is null),
            _ => true,
        };
    }

    private static bool FitsLength(int? desired, int? current) => desired is null || (current is { } was && desired >= was);

    // The name of a type without its arguments, and the first of them.
    private static (string Name, int? First) NameOf(string type)
    {
        var text = NativeType(type);
        var open = text.IndexOf('(', StringComparison.Ordinal);
        var close = text.IndexOf(')', StringComparison.Ordinal);
        if (open < 0 || close < open)
        {
            return (text, null);
        }

        var first = text[(open + 1)..close].Split(',')[0];
        return (
            Spaces().Replace(text[..open] + " " + text[(close + 1)..], " ").Trim(),
            int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null);
    }

    // A tinyint goes from 0 to 255 in SQL Server and from -128 to 127 in MySQL: each side takes the more careful reading.
    private static (decimal Min, decimal Max)? IntegerRange(string name, bool desired) => name switch
    {
        "tinyint" => desired ? (0, 127) : (-128, 255),
        "smallint" or "int2" or "smallserial" => (short.MinValue, short.MaxValue),
        "mediumint" => (-8_388_608, 8_388_607),
        "int" or "integer" or "int4" or "serial" => (int.MinValue, int.MaxValue),
        "bigint" or "int8" or "bigserial" => (long.MinValue, long.MaxValue),
        "tinyint unsigned" => (0, byte.MaxValue),
        "smallint unsigned" => (0, ushort.MaxValue),
        "mediumint unsigned" => (0, 16_777_215),
        "int unsigned" or "integer unsigned" => (0, uint.MaxValue),
        "bigint unsigned" => (0, ulong.MaxValue),
        _ => null,
    };

    // The types without a length that only differ by how much they hold; "text" and "blob" are the 64 KiB ones only in MySQL,
    // where the larger ones exist.
    private static int Capacity(string name) => name switch
    {
        "tinytext" or "tinyblob" => 0,
        "mediumtext" or "mediumblob" => 2,
        "longtext" or "longblob" => 3,
        _ => 1,
    };

    public static Match Default(SchemaColumn desired, SchemaColumn current, bool sameDialect)
    {
        var a = NormalizeDefault(desired.DefaultValue);
        var b = NormalizeDefault(current.DefaultValue);
        if (a == b)
        {
            return Match.Equal;
        }

        if (sameDialect || (a is not null && b is not null && Literal().IsMatch(a) && Literal().IsMatch(b)))
        {
            return Match.Different;
        }

        // One side has no default and the other a literal is a difference; an expression across dialects cannot be compared.
        return a is null && b is not null && Literal().IsMatch(b) || b is null && a is not null && Literal().IsMatch(a) ? Match.Different : Match.Unknown;
    }

    public static string? NormalizeDefault(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        text = StripParentheses(text);
        text = Cast().Replace(text, string.Empty);
        if (text.Length > 1 && (text[0] == 'N' || text[0] == 'n') && text[1] == '\'')
        {
            text = text[1..];
        }

        return StripParentheses(LowerOutsideQuotes(Spaces().Replace(text, " ")));
    }

    /// <summary>An expression of a check without spaces, redundant parentheses or case (outside quotes).</summary>
    public static string Expression(string expression) => CheckExpression.Canonical(Cast().Replace(expression, string.Empty));

    public static string Action(string action) =>
        string.IsNullOrWhiteSpace(action) || action.Trim().Equals("RESTRICT", StringComparison.OrdinalIgnoreCase)
            ? "NO ACTION"
            : action.Trim().ToUpperInvariant();

    private static string StripParentheses(string text)
    {
        while (text.Length > 1 && text[0] == '(' && text[^1] == ')' && Balanced(text[1..^1]))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    private static bool Balanced(string text)
    {
        var depth = 0;
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
            }
            else if (!quoted && ch == '(')
            {
                depth++;
            }
            else if (!quoted && ch == ')' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0 && !quoted;
    }

    private static string LowerOutsideQuotes(string text)
    {
        var builder = new StringBuilder(text.Length);
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
            }

            builder.Append(quoted ? ch : char.ToLowerInvariant(ch));
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(tinyint|smallint|mediumint|int|integer|bigint)\(\d+\)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IntegerWidth();

    [GeneratedRegex(@"::[a-zA-Z_][a-zA-Z0-9_ ]*(\(\d+(,\s*\d+)?\))?(\[\])?", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Cast();

    [GeneratedRegex(@"^(-?\d+(\.\d+)?|'([^']|'')*')$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Literal();
}
