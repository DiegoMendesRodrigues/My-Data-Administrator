using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Builds the <c>find</c> envelope of one page of a collection (ADR-MDA-023). Values are written by a JSON writer as
/// values, so they can never change the structure of the command; names must be fields the page knows.
/// </summary>
internal sealed class MongoDbBrowseProvider : IDataBrowseProvider
{
    private const string RegexSpecials = "\\^$.|?*+()[]{}-/";

    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Build(query, query.Offset, query.PageSize + 1);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("mongodb.unsupported", "The MongoDB connector does not export.");

    private static Result<DatabaseCommand> Build(DataPageQuery query, int skip, int limit)
    {
        if (!MongoDbObjectId.TryParseCollection(query.ObjectId, out var database, out var collection))
        {
            return Error.Validation("browse.object_invalid", "Only collections can be browsed.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)) || query.Sort.Any(s => !known.Contains(s.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter or sort names a field the collection does not have.");
        }

        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("find", collection);
            json.WriteString("database", database);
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

            json.WritePropertyName("sort");
            json.WriteStartObject();
            if (query.Sort.Count == 0)
            {
                json.WriteNumber("_id", 1);
            }

            foreach (var sort in query.Sort)
            {
                json.WriteNumber(sort.Column, sort.Descending ? -1 : 1);
            }

            json.WriteEndObject();
            json.WriteNumber("skip", skip);
            json.WriteNumber("limit", limit);
            json.WriteEndObject();
        }

        return new DatabaseCommand(Encoding.UTF8.GetString(stream.ToArray()), new Dictionary<string, object?>(), null, true);
    }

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
                Operator(json, "$ne", null, filter.Column);
                break;
            case BrowseOperator.Equals:
                WriteValue(json, filter.Value, filter.Column);
                break;
            case BrowseOperator.NotEquals:
                Operator(json, "$ne", filter.Value, filter.Column);
                break;
            case BrowseOperator.Less:
                Operator(json, "$lt", filter.Value, filter.Column);
                break;
            case BrowseOperator.LessOrEqual:
                Operator(json, "$lte", filter.Value, filter.Column);
                break;
            case BrowseOperator.Greater:
                Operator(json, "$gt", filter.Value, filter.Column);
                break;
            case BrowseOperator.GreaterOrEqual:
                Operator(json, "$gte", filter.Value, filter.Column);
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

    private static void Operator(Utf8JsonWriter json, string name, object? value, string column)
    {
        json.WriteStartObject();
        json.WritePropertyName(name);
        WriteValue(json, value, column);
        json.WriteEndObject();
    }

    private static void Regex(Utf8JsonWriter json, string pattern)
    {
        json.WriteStartObject();
        json.WriteString("$regex", pattern);
        json.WriteString("$options", "i");
        json.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter json, object? value, string column)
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
                json.WriteStartObject();
                json.WriteString("$date", dt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                json.WriteEndObject();
                break;
            case DateTimeOffset dto:
                json.WriteStartObject();
                json.WriteString("$date", dto.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                json.WriteEndObject();
                break;
            case string s when column == "_id" && IsObjectId(s):
                json.WriteStartObject();
                json.WriteString("$oid", s);
                json.WriteEndObject();
                break;
            default:
                json.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
        }
    }

    private static bool IsObjectId(string text) => text.Length == 24 && text.All(Uri.IsHexDigit);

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
