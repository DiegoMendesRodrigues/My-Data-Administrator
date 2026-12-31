using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.DataEditing;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>
/// Turns a value read from the source into the value written to the target column (ADR-MDA-027). Values keep their
/// type whenever the target accepts it as it is (decimal digits, <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and its
/// offset, bytes); other values go through their invariant text and the parser of the edit grid, never through the culture.
/// </summary>
internal static class TransferValues
{
    /// <summary>The error code of a value that does not fit the type of its target column.</summary>
    public const string InvalidCode = "transfer.value_invalid";

    /// <summary>The error code of a spatial value, which is not copied between databases.</summary>
    public const string SpatialCode = "transfer.spatial_unsupported";

    /// <summary>The error code of a value the driver of the source could not read.</summary>
    public const string UnreadableCode = "transfer.value_unreadable";

    /// <summary>
    /// Whether the value is the <c>&lt;type name&gt;</c> a connector gives for what its driver could not read. Text columns are left
    /// out, as they may hold such a text, and so is XML, which is longer than one opening tag.
    /// </summary>
    public static bool IsUnreadable(object? value, BrowseValueKind sourceKind) =>
        sourceKind != BrowseValueKind.Text && value is string { Length: > 2 } text && text[0] == '<' && text[^1] == '>'
        && text.AsSpan(1, text.Length - 2).IndexOfAny('<', '>', '/') < 0;

    /// <summary>
    /// Converts <paramref name="value"/> for a column of <paramref name="kind"/> and <paramref name="dataType"/>; the error code is
    /// set on failure.
    /// </summary>
    public static (object? Value, string? ErrorCode) Convert(object? value, BrowseValueKind kind, string? dataType = null)
    {
        if (value is null or DBNull)
        {
            return (null, null);
        }

        // A spatial value is never written to another database (ADR-MDA-079): the column is refused, not converted.
        if (value is SpatialValue)
        {
            return (null, SpatialCode);
        }

        switch (kind)
        {
            case BrowseValueKind.Text:
                return (value as string ?? Text(value), null);
            case BrowseValueKind.Integer:
                return value switch
                {
                    sbyte or byte or short or ushort or int or uint or long => (System.Convert.ToInt64(value, CultureInfo.InvariantCulture), null),

                    // MySQL reads tinyint(1) as a boolean.
                    bool flag => (flag ? 1L : 0L, null),
                    _ => Parse(kind, value),
                };
            case BrowseValueKind.Decimal:
                return value switch
                {
                    decimal => (value, null),

                    // As it is: a decimal holds neither the smallest nor the largest numbers of a floating point column.
                    double or float when EditValueParser.IsApproximate(dataType) => (value, null),
                    sbyte or byte or short or ushort or int or uint or long => (System.Convert.ToDecimal(value, CultureInfo.InvariantCulture), null),
                    _ => Parse(kind, value, dataType),
                };
            case BrowseValueKind.Boolean:
                return value switch
                {
                    bool => (value, null),
                    sbyte or byte or short or ushort or int or uint or long => System.Convert.ToInt64(value, CultureInfo.InvariantCulture) switch
                    {
                        0 => (false, null),
                        1 => (true, null),
                        _ => (null, InvalidCode),
                    },
                    _ => Parse(kind, value),
                };
            case BrowseValueKind.DateTime:
                return value switch
                {
                    DateTime or DateTimeOffset or TimeSpan or TimeOnly => (value, null),
                    DateOnly day => (day.ToDateTime(TimeOnly.MinValue), null),

                    // MySQL accepts a date that does not exist anywhere else.
                    string text when IsZeroDate(text) => (null, null),
                    _ => Parse(kind, value),
                };
            case BrowseValueKind.Binary:
                return value is byte[]? (value, null) : (null, InvalidCode);
            default:
                return (value, null);
        }
    }

    /// <summary>Whether the text is MySQL's zero date, with or without a time.</summary>
    internal static bool IsZeroDate(string text) => text.StartsWith("0000-00-00", StringComparison.Ordinal);

    private static (object? Value, string? ErrorCode) Parse(BrowseValueKind kind, object value, string? dataType = null)
    {
        var parsed = EditValueParser.Parse(kind, Text(value), dataType);
        return parsed.IsSuccess ? (parsed.Value, null) : (null, InvalidCode);
    }

    /// <summary>The invariant text of a value: round-trip formats for dates and numbers, hexadecimal for bytes.</summary>
    internal static string Text(object value) => value switch
    {
        string text => text,
        bool flag => flag ? "true" : "false",
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset offset => offset.ToString("O", CultureInfo.InvariantCulture),
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        Guid id => id.ToString("D"),
        byte[] bytes => System.Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
