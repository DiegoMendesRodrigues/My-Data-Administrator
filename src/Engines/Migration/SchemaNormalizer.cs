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
    /// <summary>The schemas each dialect treats as its default; a table in one of them matches a table without a schema.</summary>
    public static string Schema(string? schema) =>
        schema is null || schema.Equals("public", StringComparison.OrdinalIgnoreCase) || schema.Equals("dbo", StringComparison.OrdinalIgnoreCase)
            || schema.Equals("main", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : schema.ToLowerInvariant();

    public static string TableKey(string? schema, string name) => Schema(schema) + "|" + name.ToLowerInvariant();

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

    /// <summary>Whether going from <paramref name="current"/> to <paramref name="desired"/> keeps every value (a wider type).</summary>
    public static bool Widens(SchemaColumn desired, SchemaColumn current)
    {
        if (desired.PortableType is not { } to || current.PortableType is not { } from)
        {
            return false;
        }

        if (to == from)
        {
            return to switch
            {
                AdminColumnType.Text or AdminColumnType.Binary => desired.Length is null || (current.Length is { } was && desired.Length >= was),
                AdminColumnType.Decimal => (desired.Precision ?? 0) - (desired.Scale ?? 0) >= (current.Precision ?? 0) - (current.Scale ?? 0)
                    && (desired.Scale ?? 0) >= (current.Scale ?? 0),
                _ => true,
            };
        }

        return (from, to) is (AdminColumnType.Integer, AdminColumnType.BigInteger) or (AdminColumnType.Integer or AdminColumnType.BigInteger, AdminColumnType.Decimal)
            or (AdminColumnType.Date, AdminColumnType.DateTime) or (AdminColumnType.DateTime, AdminColumnType.DateTimeOffset);
    }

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
    public static string Expression(string expression)
    {
        var text = LowerOutsideQuotes(Cast().Replace(expression, string.Empty));
        var builder = new StringBuilder();
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
            }

            if (quoted || !(char.IsWhiteSpace(ch) || ch is '(' or ')' or '[' or ']' or '"' or '`'))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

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
