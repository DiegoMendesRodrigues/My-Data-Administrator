using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>
/// Writes the filters of a page as the <c>filter</c> of a document command. Values go through the JSON writer as values, so they
/// can never change the structure of the command; the dialects differ in how they write some values and a regular expression.
/// </summary>
/// <param name="writeValue">Writes a value of the named field; it may fall back to <see cref="WriteScalar"/>.</param>
/// <param name="writeRegex">Writes the operand of a case-insensitive regular expression.</param>
public sealed class DocumentFilterWriter(Action<Utf8JsonWriter, object?, string> writeValue, Action<Utf8JsonWriter, string> writeRegex)
{
    private const string RegexSpecials = "\\^$.|?*+()[]{}-/";

    /// <summary>Writes <c>"filter": {"$and": [...]}</c>, or nothing when there are no filters.</summary>
    public void Write(Utf8JsonWriter json, IReadOnlyList<BrowseFilter> filters)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Count == 0)
        {
            return;
        }

        json.WriteStartObject("filter");
        json.WriteStartArray("$and");
        foreach (var filter in filters)
        {
            WriteFilter(json, filter);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>Writes null, booleans, numbers and text as JSON values.</summary>
    public static void WriteScalar(Utf8JsonWriter json, object? value)
    {
        ArgumentNullException.ThrowIfNull(json);
        switch (value)
        {
            case null:
                json.WriteNullValue();
                break;
            case bool b:
                json.WriteBooleanValue(b);
                break;
            case long or int or short or byte:
                json.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            case double d:
                json.WriteNumberValue(d);
                break;
            case decimal m:
                json.WriteNumberValue(m);
                break;
            default:
                json.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
        }
    }

    /// <summary>The instant of a date value in UTC as ISO 8601 with milliseconds, or null when <paramref name="value"/> is not a date.</summary>
    public static string? IsoInstant(object? value)
    {
        DateTime? utc = value switch
        {
            DateTime dt => dt.ToUniversalTime(),
            DateTimeOffset dto => dto.UtcDateTime,
            _ => null,
        };
        return utc?.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    private void WriteFilter(Utf8JsonWriter json, BrowseFilter filter)
    {
        json.WriteStartObject();
        json.WritePropertyName(filter.Column);
        switch (filter.Operator)
        {
            case BrowseOperator.IsNull:
                json.WriteNullValue();
                break;
            case BrowseOperator.IsNotNull:
                WriteOperator(json, "$ne", null, filter.Column);
                break;
            case BrowseOperator.Equals:
                writeValue(json, filter.Value, filter.Column);
                break;
            case BrowseOperator.NotEquals:
                WriteOperator(json, "$ne", filter.Value, filter.Column);
                break;
            case BrowseOperator.Less:
                WriteOperator(json, "$lt", filter.Value, filter.Column);
                break;
            case BrowseOperator.LessOrEqual:
                WriteOperator(json, "$lte", filter.Value, filter.Column);
                break;
            case BrowseOperator.Greater:
                WriteOperator(json, "$gt", filter.Value, filter.Column);
                break;
            case BrowseOperator.GreaterOrEqual:
                WriteOperator(json, "$gte", filter.Value, filter.Column);
                break;
            case BrowseOperator.Contains:
                writeRegex(json, EscapeRegex(filter.Value));
                break;
            default:
                writeRegex(json, "^" + EscapeRegex(filter.Value));
                break;
        }

        json.WriteEndObject();
    }

    private void WriteOperator(Utf8JsonWriter json, string name, object? value, string column)
    {
        json.WriteStartObject();
        json.WritePropertyName(name);
        writeValue(json, value, column);
        json.WriteEndObject();
    }

    private static string EscapeRegex(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        var builder = new StringBuilder(text.Length + 4);
        foreach (var c in text)
        {
            if (RegexSpecials.Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
