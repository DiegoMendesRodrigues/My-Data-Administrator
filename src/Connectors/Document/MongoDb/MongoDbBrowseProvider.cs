using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Builds the <c>find</c> envelope of one page of a collection (ADR-MDA-023). Values are written by a JSON writer as
/// values, so they can never change the structure of the command; names must be fields the page knows.
/// </summary>
internal sealed class MongoDbBrowseProvider : IDataBrowseProvider
{
    private static readonly DocumentFilterWriter Filters = new(WriteValue, WriteRegex);

    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Build(query, query.Offset, query.PageSize + 1);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("mongodb.unsupported", "The MongoDB connector does not export.");

    // A regular expression with the term escaped, on the text fields asked for (ADR-MDA-074).
    public Result<DatabaseCommand> BuildSearchCommand(DataSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!MongoDbObjectId.TryParseCollection(query.ObjectId, out var database, out var collection)
            || query.SearchColumns.Count == 0 || query.Term.Length == 0 || query.Limit < 1)
        {
            return Error.Validation("browse.object_invalid", "Only collections can be searched.");
        }

        var pattern = Regex.Escape(query.Term);
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("find", collection);
            json.WriteString("database", database);
            json.WritePropertyName("filter");
            json.WriteStartObject();
            json.WritePropertyName("$or");
            json.WriteStartArray();
            foreach (var column in query.SearchColumns)
            {
                json.WriteStartObject();
                json.WritePropertyName(column);
                WriteRegex(json, pattern);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteNumber("limit", query.Limit + 1);
            json.WriteEndObject();
        }

        return new DatabaseCommand(Encoding.UTF8.GetString(buffer.WrittenSpan), new Dictionary<string, object?>(), null, true);
    }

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

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("find", collection);
            json.WriteString("database", database);
            Filters.Write(json, query.Filters);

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

        return new DatabaseCommand(Encoding.UTF8.GetString(buffer.WrittenSpan), new Dictionary<string, object?>(), null, true);
    }

    private static void WriteRegex(Utf8JsonWriter json, string pattern)
    {
        json.WriteStartObject();
        json.WriteString("$regex", pattern);
        json.WriteString("$options", "i");
        json.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter json, object? value, string column)
    {
        if (DocumentFilterWriter.IsoInstant(value) is { } instant)
        {
            WriteExtended(json, "$date", instant);
        }
        else if (column == "_id" && value is string id && IsObjectId(id))
        {
            WriteExtended(json, "$oid", id);
        }
        else
        {
            DocumentFilterWriter.WriteScalar(json, value);
        }
    }

    private static void WriteExtended(Utf8JsonWriter json, string type, string value)
    {
        json.WriteStartObject();
        json.WriteString(type, value);
        json.WriteEndObject();
    }

    private static bool IsObjectId(string text) => text.Length == 24 && text.All(Uri.IsHexDigit);
}
