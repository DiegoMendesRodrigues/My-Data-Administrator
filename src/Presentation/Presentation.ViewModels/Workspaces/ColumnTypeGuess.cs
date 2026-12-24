using System.Globalization;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Contracts.Admin;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// The portable type of a new column, from the values of a file. It only suggests what the import can convert back
/// (invariant culture, ISO dates); anything in doubt is text.
/// </summary>
internal static partial class ColumnTypeGuess
{
    public static (AdminColumnType Type, int? Precision, int? Scale) Of(IEnumerable<string?> values)
    {
        var filled = values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).ToArray();
        if (filled.Length == 0)
        {
            return (AdminColumnType.Text, null, null);
        }

        if (filled.All(v => v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase)))
        {
            return (AdminColumnType.Boolean, null, null);
        }

        // "007" is a code, not a number.
        if (filled.All(v => Whole().IsMatch(v) && long.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)))
        {
            return filled.All(v => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
                ? (AdminColumnType.Integer, null, null)
                : (AdminColumnType.BigInteger, null, null);
        }

        if (filled.All(v => Number().IsMatch(v)))
        {
            var parts = filled.Select(v => v.TrimStart('-', '+').Split('.')).ToArray();
            var whole = parts.Max(p => p[0].Length);
            var scale = parts.Max(p => p.Length > 1 ? p[1].Length : 0);
            var precision = Math.Max(18, whole + scale);
            return precision <= 38 ? (AdminColumnType.Decimal, precision, scale) : (AdminColumnType.Double, null, null);
        }

        if (filled.All(v => DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
        {
            return (AdminColumnType.Date, null, null);
        }

        if (filled.All(v => Moment().IsMatch(v) && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _)))
        {
            return filled.Any(v => Offset().IsMatch(v)) ? (AdminColumnType.DateTimeOffset, null, null) : (AdminColumnType.DateTime, null, null);
        }

        return (AdminColumnType.Text, null, null);
    }

    [GeneratedRegex(@"^[+-]?(0|[1-9][0-9]*)$")]
    private static partial Regex Whole();

    [GeneratedRegex(@"^[+-]?(0|[1-9][0-9]*)(\.[0-9]+)?$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}")]
    private static partial Regex Moment();

    [GeneratedRegex(@"(Z|[+-][0-9]{2}(:?[0-9]{2})?)$")]
    private static partial Regex Offset();
}
