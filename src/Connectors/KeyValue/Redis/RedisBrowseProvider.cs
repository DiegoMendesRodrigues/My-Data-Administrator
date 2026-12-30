using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Builds the <c>scan</c> envelope of one page of the keys of a database (ADR-MDA-024). Values are written as JSON strings, so they
/// cannot change the structure of the command; glob characters typed by the user are escaped. Keys are listed in order, so a sort
/// by column is not supported.
/// </summary>
internal sealed class RedisBrowseProvider : IDataBrowseProvider
{
    private const string GlobSpecials = "\\*?[]^-";

    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!RedisObjectId.TryParseKeys(query.ObjectId, out var database))
        {
            return Error.Validation("browse.object_invalid", "Only the keys of a database can be browsed.");
        }

        if (query.Sort.Count > 0)
        {
            return Error.Unsupported("browse.sort_unsupported", "Keys are listed in order; sorting by a column is not supported.");
        }

        var pattern = "*";
        string? type = null;
        foreach (var filter in query.Filters)
        {
            var text = Convert.ToString(filter.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            switch (filter.Column, filter.Operator)
            {
                case ("key", BrowseOperator.Equals):
                    pattern = Escape(text);
                    break;
                case ("key", BrowseOperator.Contains):
                    pattern = "*" + Escape(text) + "*";
                    break;
                case ("key", BrowseOperator.StartsWith):
                    pattern = Escape(text) + "*";
                    break;
                case ("type", BrowseOperator.Equals):
                    type = text.ToLowerInvariant();
                    break;
                default:
                    return Error.Unsupported("browse.filter_unsupported", "Only key (equals, contains, starts with) and type (equals) can be filtered.");
            }
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("scan", pattern);
            json.WriteNumber("database", database);
            if (type is not null)
            {
                json.WriteString("type", type);
            }

            json.WriteNumber("skip", query.Offset);
            json.WriteNumber("limit", query.PageSize + 1);
            json.WriteEndObject();
        }

        return new DatabaseCommand(Encoding.UTF8.GetString(buffer.WrittenSpan), new Dictionary<string, object?>(), null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("redis.unsupported", "The Redis connector does not export.");

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 4);
        foreach (var c in text)
        {
            if (GlobSpecials.Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
