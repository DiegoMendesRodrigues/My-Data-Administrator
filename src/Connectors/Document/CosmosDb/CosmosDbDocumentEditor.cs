using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Writes one item (ADR-MDA-103). The <c>_etag</c> read with it refuses an item changed by someone else, and its partition key
/// cannot change. A write is sent once.
/// </summary>
internal sealed class CosmosDbDocumentEditor : IDocumentEditProvider
{
    /// <summary>Largest item, as text, that can be edited.</summary>
    internal const int MaxTextBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static readonly string[] SystemProperties = ["_rid", "_self", "_etag", "_attachments", "_ts"];

    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        if (!CosmosDbObjectId.TryParseContainer(objectId, out var database, out var container) || RowId(documentId) is not { } row)
        {
            return CosmosDbErrors.ObjectNotFound;
        }

        try
        {
            using var response = await cosmos.Client.GetContainer(database, container)
                .ReadItemStreamAsync(row.Id, row.PartitionKey, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return ItemEditErrors.Conflict;
            }

            if (!response.IsSuccessStatusCode)
            {
                return CosmosDbErrors.FromStatus(response.StatusCode, response.ErrorMessage);
            }

            var node = (await JsonNode.ParseAsync(response.Content, cancellationToken: cancellationToken).ConfigureAwait(false))!.AsObject();
            var etag = node["_etag"]?.GetValue<string>();
            foreach (var name in SystemProperties)
            {
                node.Remove(name);
            }

            var text = node.ToJsonString(Indented);
            var reason = Encoding.UTF8.GetByteCount(text) > MaxTextBytes ? DocumentReadOnlyReason.TooLarge : DocumentReadOnlyReason.None;
            return new DocumentSnapshot(text, text, reason) { Version = etag };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Result<IReadOnlyList<DocumentFieldChange>> Compare(DocumentChange change)
    {
        var parsed = Items(change);
        return parsed.IsFailure
            ? parsed.Error!
            : Result<IReadOnlyList<DocumentFieldChange>>.Success(parsed.Value.Changes);
    }

    public async Task<Result<Unit>> ApplyAsync(
        IDatabaseSession session, string objectId, DocumentChange change, CancellationToken cancellationToken)
    {
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        if (!cosmos.IsOpen)
        {
            return CosmosDbErrors.SessionClosed;
        }

        if (cosmos.ReadOnly)
        {
            return CosmosDbErrors.ReadOnly;
        }

        if (!CosmosDbObjectId.TryParseContainer(objectId, out var database, out var container))
        {
            return CosmosDbErrors.ObjectNotFound;
        }

        var parsed = Items(change);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var target = cosmos.Client.GetContainer(database, container);
        string path;
        try
        {
            var properties = await target.ReadContainerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (properties.Resource.PartitionKeyPaths is not [var only])
            {
                return Error.Unsupported("cosmosdb.unsupported", "Items of a container with a hierarchical partition key are not edited.");
            }

            path = only;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        var (original, edited, _) = parsed.Value;
        var checkedKey = Target(path, original, edited);
        if (checkedKey.IsFailure)
        {
            return checkedKey.Error!;
        }

        var (id, key) = checkedKey.Value;
        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var options = new ItemRequestOptions { IfMatchEtag = change.Version, EnableContentResponseOnWrite = false };
        try
        {
            using var body = edited is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(edited.ToJsonString()));
            using var response = change.Kind switch
            {
                DocumentChangeKind.Insert => await target.CreateItemStreamAsync(body!, key, cancellationToken: cancellationToken).ConfigureAwait(false),
                DocumentChangeKind.Delete => await target.DeleteItemStreamAsync(id, key, options, cancellationToken).ConfigureAwait(false),
                _ => await target.ReplaceItemStreamAsync(body!, id, key, options, cancellationToken).ConfigureAwait(false),
            };
            return Outcome(response.StatusCode, response.ErrorMessage, change.Kind);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    /// <summary>What the status of a write means.</summary>
    internal static Result<Unit> Outcome(HttpStatusCode status, string? message, DocumentChangeKind kind) => (int)status switch
    {
        >= 200 and < 300 => Unit.Value,
        412 => ItemEditErrors.Conflict,
        404 when kind != DocumentChangeKind.Insert => ItemEditErrors.Conflict,
        409 => ItemEditErrors.Rejected("an item with this id already exists in the partition."),
        408 => ItemEditErrors.ResultUnknown,
        >= 400 and < 500 => ItemEditErrors.Rejected(CosmosDbErrors.FromStatus(status, message).Message),
        _ => ItemEditErrors.ResultUnknown,
    };

    /// <summary>The id and partition key of a write; an update must keep both. Pure.</summary>
    internal static Result<(string Id, PartitionKey Key)> Target(string partitionPath, JsonObject? original, JsonObject? edited)
    {
        var identity = original ?? edited!;
        if (Text(identity, "id") is not { Length: > 0 } id)
        {
            return Error.Validation("cosmosdb.item_id_invalid", "An item needs a text id.");
        }

        var segments = partitionPath.Trim('/').Split('/').Select(s => s.Trim('"')).ToArray();
        var value = Property(identity, segments, out var defined);
        if (original is not null && edited is not null)
        {
            var after = Property(edited, segments, out var stillDefined);
            if (Text(edited, "id") != id || defined != stillDefined || value?.ToJsonString() != after?.ToJsonString())
            {
                return Error.Validation("cosmosdb.id_cannot_change", "The id and the partition key of an item cannot change.");
            }
        }

        return Key(value, defined) is { } key
            ? (id, key)
            : Error.Validation("cosmosdb.partition_key_invalid", "The partition key must be a text, a number, true, false or null.");
    }

    /// <summary>The row id of a grid row, <c>{"id":"a","pk":value}</c>; <c>pk</c> is left out when the item has none.</summary>
    internal static string? WriteRowId(string partitionPath, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var row = new JsonObject { ["id"] = id.GetString() };
        var current = item;
        foreach (var segment in partitionPath.Trim('/').Split('/').Select(s => s.Trim('"')))
        {
            // A projection that leaves the property out reads as "no partition key", which only finds items without one.
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
            {
                return row.ToJsonString();
            }
        }

        if (current.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            return null;
        }

        row["pk"] = JsonNode.Parse(current.GetRawText());
        return row.ToJsonString();
    }

    private static (string Id, PartitionKey PartitionKey)? RowId(string documentId)
    {
        if (Parse(documentId) is not { } row || Text(row, "id") is not { Length: > 0 } id)
        {
            return null;
        }

        var defined = row.TryGetPropertyValue("pk", out var value);
        return Key(value, defined) is { } key ? (id, key) : null;
    }

    private static PartitionKey? Key(JsonNode? value, bool defined)
    {
        if (!defined)
        {
            return PartitionKey.None;
        }

        if (value is null)
        {
            return PartitionKey.Null;
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => new PartitionKey(value.GetValue<string>()),
            JsonValueKind.Number => new PartitionKey(double.Parse(value.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)),
            JsonValueKind.True => new PartitionKey(true),
            JsonValueKind.False => new PartitionKey(false),
            _ => null,
        };
    }

    private static JsonNode? Property(JsonObject item, string[] segments, out bool defined)
    {
        JsonNode? current = item;
        foreach (var segment in segments)
        {
            if (current is not JsonObject node || !node.TryGetPropertyValue(segment, out current))
            {
                defined = false;
                return null;
            }
        }

        defined = true;
        return current;
    }

    private static string? Text(JsonObject item, string name) =>
        item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static Result<(JsonObject? Original, JsonObject? Edited, List<DocumentFieldChange> Changes)> Items(DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var invalid = Error.Validation("cosmosdb.item_invalid", "The text is not one valid JSON object of up to 1 MiB.");
        JsonObject? original = null;
        JsonObject? edited = null;
        if (change.Kind != DocumentChangeKind.Insert)
        {
            if ((original = Parse(change.Original)) is null)
            {
                return invalid;
            }

            if (string.IsNullOrEmpty(change.Version))
            {
                return Error.Validation("cosmosdb.item_id_invalid", "The item has no ETag to guard it.");
            }
        }

        if (change.Kind != DocumentChangeKind.Delete && (edited = Parse(change.Edited)) is null)
        {
            return invalid;
        }

        var changes = new List<DocumentFieldChange>();
        var names = (original?.Select(p => p.Key) ?? []).Union(edited?.Select(p => p.Key) ?? [], StringComparer.Ordinal);
        foreach (var name in names.Where(n => !SystemProperties.Contains(n)))
        {
            var before = original is not null && original.TryGetPropertyValue(name, out var b) ? b?.ToJsonString() ?? "null" : null;
            var after = edited is not null && edited.TryGetPropertyValue(name, out var a) ? a?.ToJsonString() ?? "null" : null;
            if (before != after)
            {
                changes.Add(new DocumentFieldChange(name, before, after));
            }
        }

        return change.Kind == DocumentChangeKind.Update && changes.Count == 0
            ? Error.Validation("cosmosdb.no_changes", "Nothing changed.")
            : (original, edited, changes);
    }

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
