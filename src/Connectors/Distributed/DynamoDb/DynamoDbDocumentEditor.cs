using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Writes one item, shown as DynamoDB JSON, always with a condition (ADR-MDA-102): an insert only when the key is free, an
/// update or delete only when the attributes still hold what was read. A write is sent once.
/// </summary>
internal sealed class DynamoDbDocumentEditor : IDocumentEditProvider
{
    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        if (session is not DynamoDbSession dynamo)
        {
            return DynamoDbErrors.SessionMismatch;
        }

        if (!DynamoDbObjectId.TryParseTable(objectId, out var table) || DynamoDbJson.Read(documentId) is not { } key)
        {
            return DynamoDbErrors.ObjectNotFound;
        }

        try
        {
            var response = await dynamo.Client.GetItemAsync(
                new GetItemRequest { TableName = table, Key = key, ConsistentRead = true }, cancellationToken).ConfigureAwait(false);
            if (response.Item is not { Count: > 0 } item)
            {
                return ItemEditErrors.Conflict;
            }

            var text = DynamoDbJson.Write(item, indented: true);
            var reason = text.Length > DynamoDbJson.MaxTextBytes ? DocumentReadOnlyReason.TooLarge : DocumentReadOnlyReason.None;
            return new DocumentSnapshot(text, text, reason);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DynamoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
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
        if (session is not DynamoDbSession dynamo)
        {
            return DynamoDbErrors.SessionMismatch;
        }

        if (!dynamo.IsOpen)
        {
            return DynamoDbErrors.SessionClosed;
        }

        if (dynamo.ReadOnly)
        {
            return DynamoDbErrors.ReadOnly;
        }

        if (!DynamoDbObjectId.TryParseTable(objectId, out var table))
        {
            return DynamoDbErrors.ObjectNotFound;
        }

        var parsed = Items(change);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        List<string> keys;
        try
        {
            var description = await dynamo.Client.DescribeTableAsync(table, cancellationToken).ConfigureAwait(false);
            keys = [.. description.Table.KeySchema.Select(k => k.AttributeName)];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DynamoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        var (original, edited, changes) = parsed.Value;
        var identity = original ?? edited!;
        if (keys.Any(k => !identity.ContainsKey(k)))
        {
            return Error.Validation("dynamodb.key_required", "The item needs every attribute of the table key.");
        }

        if (change.Kind == DocumentChangeKind.Update && changes.Any(c => keys.Contains(c.Field)))
        {
            return Error.Validation("dynamodb.id_cannot_change", "The key of an item cannot change.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var key = keys.ToDictionary(k => k, k => identity[k], StringComparer.Ordinal);
        try
        {
            if (change.Kind == DocumentChangeKind.Insert)
            {
                await dynamo.Writer.PutItemAsync(new PutItemRequest
                {
                    TableName = table,
                    Item = edited!,
                    ConditionExpression = "attribute_not_exists(#k)",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#k"] = keys[0] },
                }, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var expression = Expression(change.Kind, keys[0], original!, edited, changes);
                if (change.Kind == DocumentChangeKind.Delete)
                {
                    await dynamo.Writer.DeleteItemAsync(new DeleteItemRequest
                    {
                        TableName = table,
                        Key = key,
                        ConditionExpression = expression.Condition,
                        ExpressionAttributeNames = expression.Names,
                        ExpressionAttributeValues = expression.Values,
                    }, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await dynamo.Writer.UpdateItemAsync(new UpdateItemRequest
                    {
                        TableName = table,
                        Key = key,
                        UpdateExpression = expression.Update,
                        ConditionExpression = expression.Condition,
                        ExpressionAttributeNames = expression.Names,
                        ExpressionAttributeValues = expression.Values,
                    }, cancellationToken).ConfigureAwait(false);
                }
            }

            return Unit.Value;
        }
        catch (ConditionalCheckFailedException)
        {
            return change.Kind == DocumentChangeKind.Insert
                ? ItemEditErrors.Rejected("an item with this key already exists.")
                : ItemEditErrors.Conflict;
        }
        catch (AmazonDynamoDBException ex) when ((int)ex.StatusCode is >= 400 and < 500)
        {
            return ItemEditErrors.Rejected(ErrorText.Limit(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    /// <summary>The condition (and, for an update, the changes) of a write; every name and value is a placeholder. Pure.</summary>
    internal static (string Condition, string? Update, Dictionary<string, string> Names, Dictionary<string, AttributeValue>? Values) Expression(
        DocumentChangeKind kind,
        string partitionKey,
        IReadOnlyDictionary<string, AttributeValue> original,
        IReadOnlyDictionary<string, AttributeValue>? edited,
        IReadOnlyList<DocumentFieldChange> changes)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { ["#k"] = partitionKey };
        var values = new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
        var conditions = new List<string> { "attribute_exists(#k)" };
        var sets = new List<string>();
        var removes = new List<string>();

        // An update checks the attributes it changes; a delete checks all it read.
        var guarded = kind == DocumentChangeKind.Delete ? original.Keys.ToList() : changes.Select(c => c.Field).ToList();
        for (var i = 0; i < guarded.Count; i++)
        {
            var name = "#a" + i.ToString(CultureInfo.InvariantCulture);
            var suffix = i.ToString(CultureInfo.InvariantCulture);
            names[name] = guarded[i];
            if (original.TryGetValue(guarded[i], out var before))
            {
                values[":o" + suffix] = before;
                conditions.Add($"{name} = :o{suffix}");
            }
            else
            {
                conditions.Add($"attribute_not_exists({name})");
            }

            if (kind != DocumentChangeKind.Update)
            {
                continue;
            }

            if (edited!.TryGetValue(guarded[i], out var after))
            {
                values[":n" + suffix] = after;
                sets.Add($"{name} = :n{suffix}");
            }
            else
            {
                removes.Add(name);
            }
        }

        var update = kind == DocumentChangeKind.Update
            ? string.Join(' ', new[]
            {
                sets.Count > 0 ? "SET " + string.Join(", ", sets) : null,
                removes.Count > 0 ? "REMOVE " + string.Join(", ", removes) : null,
            }.Where(p => p is not null))
            : null;
        return (string.Join(" AND ", conditions), update, names, values.Count > 0 ? values : null);
    }

    private static Result<(Dictionary<string, AttributeValue>? Original, Dictionary<string, AttributeValue>? Edited, List<DocumentFieldChange> Changes)> Items(
        DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var invalid = Error.Validation(
            "dynamodb.item_invalid", "The text is not an item in DynamoDB JSON of up to 1 MiB, such as {\"id\":{\"S\":\"a\"}}.");
        Dictionary<string, AttributeValue>? original = null;
        Dictionary<string, AttributeValue>? edited = null;
        if (change.Kind != DocumentChangeKind.Insert && (original = DynamoDbJson.Read(change.Original)) is null)
        {
            return invalid;
        }

        if (change.Kind != DocumentChangeKind.Delete && (edited = DynamoDbJson.Read(change.Edited)) is null)
        {
            return invalid;
        }

        var changes = new List<DocumentFieldChange>();
        foreach (var name in (original?.Keys ?? Enumerable.Empty<string>()).Union(edited?.Keys ?? Enumerable.Empty<string>(), StringComparer.Ordinal))
        {
            var before = original is not null && original.TryGetValue(name, out var b) ? DynamoDbJson.Node(b).ToJsonString() : null;
            var after = edited is not null && edited.TryGetValue(name, out var a) ? DynamoDbJson.Node(a).ToJsonString() : null;
            if (before != after)
            {
                changes.Add(new DocumentFieldChange(name, before, after));
            }
        }

        return change.Kind == DocumentChangeKind.Update && changes.Count == 0
            ? Error.Validation("dynamodb.no_changes", "Nothing changed.")
            : (original, edited, changes);
    }
}
