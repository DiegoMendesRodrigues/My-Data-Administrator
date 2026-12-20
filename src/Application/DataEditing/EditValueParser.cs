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
    /// <summary>Whether cells of this kind can be edited as text.</summary>
    public static bool IsEditable(BrowseValueKind kind) => kind is not (BrowseValueKind.Binary or BrowseValueKind.Other);

    /// <summary>Parses <paramref name="text"/>; <c>null</c> is SQL NULL.</summary>
    public static Result<object?> Parse(BrowseValueKind kind, string? text)
    {
        if (text is null)
        {
            return Result<object?>.Success(null);
        }

        var invalid = Error.Validation("edit.value_invalid", "A value does not fit the type of its column.");
        switch (kind)
        {
            case BrowseValueKind.Text:
                return text;
            case BrowseValueKind.Integer:
                return long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l) ? l : invalid;
            case BrowseValueKind.Decimal:
                return decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : invalid;
            case BrowseValueKind.Boolean:
                return text.Trim().ToUpperInvariant() switch
                {
                    "TRUE" or "1" or "T" => true,
                    "FALSE" or "0" or "F" => false,
                    _ => invalid,
                };
            case BrowseValueKind.DateTime:
                var trimmed = text.Trim();
                if (HasOffset(trimmed) && DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var offset))
                {
                    return offset;
                }

                return DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date : invalid;
            default:
                return Error.Validation("edit.column_not_editable", "This column cannot be edited.");
        }
    }

    private static bool HasOffset(string text) =>
        text.EndsWith('Z') || text.EndsWith('z')
        || (text.Length > 6 && text.Contains('T', StringComparison.Ordinal) && (text[^6] is '+' or '-') && text[^3] == ':');
}
