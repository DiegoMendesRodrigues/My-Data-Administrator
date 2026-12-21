using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Builds the <c>find</c> envelope of one page of a database (ADR-MDA-034). Values are written by a JSON writer as values, so they
/// can never change the structure of the command; names must be fields the page knows. Sorting needs a Mango index on the field:
/// the server says so when there is none.
/// </summary>
internal sealed class CouchDbBrowseProvider : IDataBrowseProvider
{
    private const string RegexSpecials = "\\^$.|?*+()[]{}-/";

    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CouchDbObjectId.TryParseDatabase(query.ObjectId, out var database))
        {
            return Error.Validation("browse.object_invalid", "Only databases can be browsed.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)) || query.Sort.Any(s => !known.Contains(s.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter or sort names a field the database does not have.");
        }

        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("find", database);
            if (query.Filters.Count > 0)
            {
                json.WritePropertyName("filter");
                json.WriteStartObject();
                json.WritePropertyName("$and");
                json.WriteStartArray();
                foreach (var filter in query.Filters)
                {
                    WriteFilter(json, filter);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            if (query.Sort.Count > 0)
            {
                json.WritePropertyName("sort");
                json.WriteStartObject();
                foreach (var sort in query.Sort)
                {
                    json.WriteNumber(sort.Column, sort.Descending ? -1 : 1);
                }

                json.WriteEndObject();
            }

            json.WriteNumber("skip", query.Offset);
            json.WriteNumber("limit", query.PageSize + 1);
            json.WriteEndObject();
        }

        return new DatabaseCommand(Encoding.UTF8.GetString(stream.ToArray()), new Dictionary<string, object?>(), null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("couchdb.unsupported", "The CouchDB connector does not export.");

    private static void WriteFilter(Utf8JsonWriter json, BrowseFilter filter)
    {
        json.WriteStartObject();
        json.WritePropertyName(filter.Column);
        switch (filter.Operator)
        {
            case BrowseOperator.IsNull:
                json.WriteNullValue();
                break;
            case BrowseOperator.IsNotNull:
                Operator(json, "$ne", null);
                break;
            case BrowseOperator.Equals:
                WriteValue(json, filter.Value);
                break;
            case BrowseOperator.NotEquals:
                Operator(json, "$ne", filter.Value);
                break;
            case BrowseOperator.Less:
                Operator(json, "$lt", filter.Value);
                break;
            case BrowseOperator.LessOrEqual:
                Operator(json, "$lte", filter.Value);
                break;
            case BrowseOperator.Greater:
                Operator(json, "$gt", filter.Value);
                break;
            case BrowseOperator.GreaterOrEqual:
                Operator(json, "$gte", filter.Value);
                break;
            case BrowseOperator.Contains:
                Regex(json, EscapeRegex(Convert.ToString(filter.Value, CultureInfo.InvariantCulture) ?? string.Empty));
                break;
            default:
                Regex(json, "^" + EscapeRegex(Convert.ToString(filter.Value, CultureInfo.InvariantCulture) ?? string.Empty));
                break;
        }

        json.WriteEndObject();
    }

    private static void Operator(Utf8JsonWriter json, string name, object? value)
    {
        json.WriteStartObject();
        json.WritePropertyName(name);
        WriteValue(json, value);
        json.WriteEndObject();
    }

    // Mango has no $options: the flag goes inside the pattern.
    private static void Regex(Utf8JsonWriter json, string pattern)
    {
        json.WriteStartObject();
        json.WriteString("$regex", "(?i)" + pattern);
        json.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter json, object? value)
    {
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
            case DateTime dt:
                json.WriteStringValue(dt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                break;
            case DateTimeOffset dto:
                json.WriteStringValue(dto.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                break;
            default:
                json.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
        }
    }

    private static string EscapeRegex(string text)
    {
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
