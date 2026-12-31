using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataEditing;

/// <summary>
/// Converts the text of a cell to a typed value, always with the invariant culture (ADR-MDA-018): decimals keep their digits,
/// date and time are ISO 8601, and a value with an offset stays a <see cref="DateTimeOffset"/> so that the zone survives.
/// </summary>
internal static class EditValueParser
{
    // One instance: an import may refuse, or only convert, millions of cells.
    private static readonly Error Invalid = Error.Validation("edit.value_invalid", "A value does not fit the type of its column.");

    /// <summary>Whether cells of this kind can be edited as text.</summary>
    public static bool IsEditable(BrowseValueKind kind) => kind is not BrowseValueKind.Other;

    /// <summary>Largest binary value accepted as hexadecimal text, in bytes (ADR-MDA-021).</summary>
    public const int MaxBinaryBytes = 8 * 1024;

    /// <summary>
    /// Parses <paramref name="text"/>; <c>null</c> is SQL NULL. <paramref name="dataType"/> tells a floating point column, which
    /// takes numbers a decimal cannot hold.
    /// </summary>
    public static Result<object?> Parse(BrowseValueKind kind, string? text, string? dataType = null)
    {
        if (text is null)
        {
            return Result<object?>.Success(null);
        }

        switch (kind)
        {
            case BrowseValueKind.Text:
                return text;
            case BrowseValueKind.Integer:
                // Many databases keep a yes/no in an integer column: "true" and "false" in any casing are 1 and 0.
                var whole = text.AsSpan().Trim();
                if (whole.Equals("true", StringComparison.OrdinalIgnoreCase))
                {
                    return 1L;
                }

                if (whole.Equals("false", StringComparison.OrdinalIgnoreCase))
                {
                    return 0L;
                }

                return long.TryParse(whole, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l) ? l : Invalid;
            case BrowseValueKind.Decimal:
                return ParseNumber(text.AsSpan().Trim(), dataType);
            case BrowseValueKind.Boolean:
                return text.Trim().ToUpperInvariant() switch
                {
                    "TRUE" or "1" or "T" => true,
                    "FALSE" or "0" or "F" => false,
                    _ => Invalid,
                };
            case BrowseValueKind.DateTime:
                var trimmed = text.Trim();
                // "01/02/2026" would be read as January 2nd: a day-month notation is refused instead of guessed (ADR-MDA-018).
                if (LooksLocal(trimmed) || !DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
                {
                    return Invalid;
                }

                // A kind means that the text has an offset, in any notation ("Z", "+00", after a "T" or a space): DateTime would
                // have moved the time to the time zone of this computer.
                return date.Kind == DateTimeKind.Unspecified
                    ? date
                    : DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var offset) ? offset : Invalid;
            case BrowseValueKind.Binary:
                return ParseHex(text);
            default:
                return Error.Validation("edit.column_not_editable", "This column cannot be edited.");
        }
    }

    /// <summary>Whether the column keeps floating point numbers (the DECFLOAT of Db2 is a decimal one).</summary>
    public static bool IsApproximate(string? dataType) =>
        dataType is not null && !dataType.Contains("DECFLOAT", StringComparison.OrdinalIgnoreCase)
        && (dataType.Contains("FLOAT", StringComparison.OrdinalIgnoreCase) || dataType.Contains("DOUBLE", StringComparison.OrdinalIgnoreCase)
            || dataType.Contains("REAL", StringComparison.OrdinalIgnoreCase));

    // A decimal rounds in silence what has more digits than it holds, and gives zero for 1e-30.
    private static Result<object?> ParseNumber(ReadOnlySpan<char> text, string? dataType)
    {
        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && (NumberText.IsExact(text, number) || (!IsApproximate(dataType) && IsOnlyNoise(text, number))))
        {
            return number;
        }

        return IsApproximate(dataType) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real) && double.IsFinite(real)
            ? real
            : Invalid;
    }

    // Text with an exponent comes from floating point: losing what is past the 28th decimal place is not losing the number.
    private static bool IsOnlyNoise(ReadOnlySpan<char> text, decimal number) =>
        number != 0 && number.Scale == 28 && text.ContainsAny('e', 'E');

    private static bool LooksLocal(string text)
    {
        var digits = 0;
        while (digits < text.Length && digits < 3 && char.IsAsciiDigit(text[digits]))
        {
            digits++;
        }

        return digits is 1 or 2 && digits < text.Length && text[digits] is '/' or '.' or '-';
    }

    /// <summary>Hexadecimal text, with or without <c>0x</c> and with white space between bytes; an empty text is an empty value.</summary>
    private static Result<object?> ParseHex(string text)
    {
        var hex = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            hex = hex[2..];
        }

        if (hex.Length % 2 != 0 || hex.Length / 2 > MaxBinaryBytes)
        {
            return Error.Validation("edit.binary_invalid", "The binary value must be hexadecimal with an even number of digits and at most 8 KiB.");
        }

        try
        {
            return Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return Error.Validation("edit.binary_invalid", "The binary value must be hexadecimal with an even number of digits and at most 8 KiB.");
        }
    }
}
