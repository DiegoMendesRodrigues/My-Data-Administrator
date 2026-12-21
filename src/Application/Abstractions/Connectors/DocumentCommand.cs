using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Kind of read a document command asks for.</summary>
public enum DocumentCommandKind
{
    /// <summary><c>find</c>: documents that match a filter.</summary>
    Find,

    /// <summary><c>countDocuments</c>: how many documents match a filter.</summary>
    Count,
}

/// <summary>
/// A read-only document command (ADR-MDA-023): the JSON envelope
/// <c>{"find":"collection","database":"optional","filter":{},"projection":{},"sort":{},"skip":0,"limit":100}</c> or
/// <c>{"countDocuments":"collection","filter":{}}</c>. Raw JSON pieces are kept as text for the driver to parse.
/// </summary>
/// <param name="Kind">Find or count.</param>
/// <param name="Database">Database named by the command, or null for the one of the session.</param>
/// <param name="Collection">Collection name.</param>
/// <param name="Filter">Filter document as JSON, or null for all documents.</param>
/// <param name="Projection">Projection document as JSON, or null.</param>
/// <param name="Sort">Sort document as JSON, or null.</param>
/// <param name="Skip">Documents to skip.</param>
/// <param name="Limit">Maximum documents to return.</param>
public sealed record DocumentCommand(
    DocumentCommandKind Kind,
    string? Database,
    string Collection,
    string? Filter,
    string? Projection,
    string? Sort,
    int Skip,
    int Limit)
{
    /// <summary>Most documents one command may return.</summary>
    public const int MaxLimit = 10_001;

    /// <summary>Limit used when the command names none.</summary>
    public const int DefaultLimit = 1_000;

    private static readonly HashSet<string> Keys = ["find", "countDocuments", "database", "filter", "projection", "sort", "skip", "limit"];

    private static readonly string[] ForbiddenOperators = ["$where", "$function", "$accumulator", "$out", "$merge"];

    /// <summary>
    /// Parses and validates the envelope. Only reads are accepted; server-side JavaScript and operators that write are
    /// refused anywhere in the filter, projection or sort. Never throws.
    /// </summary>
    public static Result<DocumentCommand> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid("The command must be a JSON object.");
            }

            string? collection = null;
            DocumentCommandKind? kind = null;
            string? database = null, filter = null, projection = null, sort = null;
            var skip = 0;
            var limit = DefaultLimit;
            foreach (var property in root.EnumerateObject())
            {
                if (!Keys.Contains(property.Name))
                {
                    return Invalid($"'{property.Name}' is not part of a read command (find, countDocuments, filter, projection, sort, skip, limit).");
                }

                var value = property.Value;
                switch (property.Name)
                {
                    case "find" or "countDocuments":
                        if (kind is not null || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                        {
                            return Invalid("The command must name one collection, as a string.");
                        }

                        kind = property.Name == "find" ? DocumentCommandKind.Find : DocumentCommandKind.Count;
                        collection = value.GetString();
                        break;
                    case "database":
                        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                        {
                            return Invalid("'database' must be a database name, as a string.");
                        }

                        database = value.GetString();
                        break;
                    case "filter" or "projection" or "sort":
                        if (value.ValueKind != JsonValueKind.Object || ContainsForbidden(value))
                        {
                            return Invalid($"'{property.Name}' must be a document without $where, $function, $accumulator, $out or $merge.");
                        }

                        var raw = value.GetRawText();
                        switch (property.Name)
                        {
                            case "filter":
                                filter = raw;
                                break;
                            case "projection":
                                projection = raw;
                                break;
                            default:
                                sort = raw;
                                break;
                        }

                        break;
                    case "skip":
                        if (!value.TryGetInt32(out skip) || skip < 0)
                        {
                            return Invalid("'skip' must be a whole number from 0.");
                        }

                        break;
                    default:
                        if (!value.TryGetInt32(out limit) || limit < 1 || limit > MaxLimit)
                        {
                            return Invalid($"'limit' must be a whole number from 1 to {MaxLimit}.");
                        }

                        break;
                }
            }

            if (kind is null || collection is null)
            {
                return Invalid("The command must start with \"find\" or \"countDocuments\" and the collection name.");
            }

            return new DocumentCommand(kind.Value, database, collection, filter, projection, sort, skip, limit);
        }
        catch (JsonException)
        {
            return new Error("document.syntax", "The command is not valid JSON.", ErrorCategory.Syntax);
        }
    }

    private static Error Invalid(string message) => new("document.command_invalid", message, ErrorCategory.Validation);

    private static bool ContainsForbidden(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (ForbiddenOperators.Contains(property.Name, StringComparer.Ordinal) || ContainsForbidden(property.Value))
                    {
                        return true;
                    }
                }

                return false;
            case JsonValueKind.Array:
                return element.EnumerateArray().Any(ContainsForbidden);
            default:
                return false;
        }
    }
}
