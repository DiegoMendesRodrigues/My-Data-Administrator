using System.Globalization;

namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// Whether the text of a number fits in a <see cref="decimal"/>. The framework rounds in silence what has more digits than it
/// holds, so a value read from a database or typed by the user would be stored, or compared, as another number.
/// </summary>
public static class NumberText
{
    // Fewer characters than this can never have more digits than a decimal keeps.
    private const int AlwaysExactLength = 28;

    /// <summary>Whether <paramref name="value"/>, parsed from <paramref name="text"/>, is the same number.</summary>
    /// <param name="text">Invariant text of a number.</param>
    /// <param name="value">What <see cref="decimal.TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out decimal)"/> gave for it.</param>
    public static bool IsExact(ReadOnlySpan<char> text, decimal value) =>
        (text.Length <= AlwaysExactLength && !text.ContainsAny('e', 'E'))
        || Normalize(text) == Normalize(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>One text for each number, whatever its notation: sign, digits without zeros around them and exponent. The text itself when it is not a number.</summary>
    /// <param name="text">Invariant text of a number, with or without an exponent.</param>
    public static string Normalize(ReadOnlySpan<char> text)
    {
        var rest = text.Trim();
        var negative = rest.Length > 0 && rest[0] == '-';
        if (rest.Length > 0 && rest[0] is '-' or '+')
        {
            rest = rest[1..];
        }

        long exponent = 0;
        var mark = rest.IndexOfAny('e', 'E');
        if (mark >= 0)
        {
            if (!int.TryParse(rest[(mark + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var written))
            {
                return text.ToString();
            }

            exponent = written;
            rest = rest[..mark];
        }

        var point = rest.IndexOf('.');
        var whole = point < 0 ? rest : rest[..point];
        var fraction = point < 0 ? default : rest[(point + 1)..];
        if (whole.Length + fraction.Length == 0 || whole.ContainsAnyExceptInRange('0', '9') || fraction.ContainsAnyExceptInRange('0', '9'))
        {
            return text.ToString();
        }

        exponent -= fraction.Length;
        var digits = string.Concat(whole, fraction).TrimStart('0');
        var significant = digits.TrimEnd('0');
        if (significant.Length == 0)
        {
            return "0";
        }

        exponent += digits.Length - significant.Length;
        return string.Create(CultureInfo.InvariantCulture, $"{(negative ? "-" : string.Empty)}{significant}E{exponent}");
    }
}
