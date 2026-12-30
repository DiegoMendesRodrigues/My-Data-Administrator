using System.Buffers;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Builds the <c>find</c> envelope of one page of a database (ADR-MDA-034). Values are written by a JSON writer as values, so they
/// can never change the structure of the command; names must be fields the page knows. Sorting needs a Mango index on the field:
/// the server says so when there is none.
/// </summary>
internal sealed class CouchDbBrowseProvider : IDataBrowseProvider
{
    private static readonly DocumentFilterWriter Filters = new(WriteValue, WriteRegex);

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

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("find", database);
            Filters.Write(json, query.Filters);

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

        return new DatabaseCommand(Encoding.UTF8.GetString(buffer.WrittenSpan), new Dictionary<string, object?>(), null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("couchdb.unsupported", "The CouchDB connector does not export.");

    // Mango has no $options: the flag goes inside the pattern.
    private static void WriteRegex(Utf8JsonWriter json, string pattern)
    {
        json.WriteStartObject();
        json.WriteString("$regex", "(?i)" + pattern);
        json.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter json, object? value, string column) =>
        DocumentFilterWriter.WriteScalar(json, DocumentFilterWriter.IsoInstant(value) ?? value);
}
