using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Tables, global secondary indexes, TTL and deletion protection (ADR-MDA-096, ADR-MDA-102). A new table is billed on demand
/// unless the definition says otherwise; after a change the call waits until the table is ACTIVE again.
/// </summary>
internal sealed partial class DynamoDbContainerAdmin : IContainerAdminProvider
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateContainer, ContainerActionKind.DropContainer, ContainerActionKind.AlterContainer,
        ContainerActionKind.CreateIndex, ContainerActionKind.DropIndex,
    };

    public IReadOnlyCollection<DatabaseObjectKind?> TargetsOf(ContainerActionKind kind) => kind switch
    {
        // There is no database level: tables are created on the connection.
        ContainerActionKind.CreateContainer => [null],
        ContainerActionKind.DropContainer or ContainerActionKind.AlterContainer => [DatabaseObjectKind.Table],
        _ => ContainerActions.DefaultTargets(kind),
    };

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        IReadOnlyList<ContainerNote> notes = action.Kind is ContainerActionKind.CreateContainer or ContainerActionKind.CreateIndex
            ? [ContainerNote.MayBeSlow]
            : [];
        return new ContainerPlan(built.Value.Text, notes);
    }

    public Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(DynamoDbErrors.Unsupported("this definition"));

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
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

        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        try
        {
            switch (built.Value.Request)
            {
                case CreateTableRequest create:
                    await dynamo.Writer.CreateTableAsync(create, cancellationToken).ConfigureAwait(false);
                    break;
                case DeleteTableRequest delete:
                    await dynamo.Writer.DeleteTableAsync(delete, cancellationToken).ConfigureAwait(false);
                    return Unit.Value;
                case UpdateTableRequest update:
                    await dynamo.Writer.UpdateTableAsync(update, cancellationToken).ConfigureAwait(false);
                    break;
                case UpdateTimeToLiveRequest ttl:
                    await dynamo.Writer.UpdateTimeToLiveAsync(ttl, cancellationToken).ConfigureAwait(false);
                    return Unit.Value;
            }
        }
        catch (AmazonDynamoDBException ex) when ((int)ex.StatusCode is >= 400 and < 500)
        {
            return ItemEditErrors.Rejected(ErrorText.Limit(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }

        await WaitUntilActiveAsync(dynamo, built.Value.Table, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    // The change was accepted; this only holds the progress bar until the table and its indexes are ready.
    private static async Task WaitUntilActiveAsync(DynamoDbSession session, string table, CancellationToken cancellationToken)
    {
        try
        {
            for (var attempt = 0; attempt < 600; attempt++)
            {
                var description = (await session.Client.DescribeTableAsync(table, cancellationToken).ConfigureAwait(false)).Table;
                if (description.TableStatus == TableStatus.ACTIVE
                    && (description.GlobalSecondaryIndexes ?? []).All(i => i.IndexStatus is null || i.IndexStatus == IndexStatus.ACTIVE))
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopping the wait, or failing to read the status, does not undo what was accepted.
        }
    }

    /// <summary>Checks an action and builds its request; pure.</summary>
    internal static Result<DynamoDbRequest> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var invalidName = Error.Validation("dynamodb.name_invalid", "A name takes 3 to 255 letters, digits and _ - .");
        var definition = Error.Validation("dynamodb.definition_invalid", "Write the definition as one JSON object with the expected fields.");
        string table;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateContainer:
                if (action.Name is null || !Name().IsMatch(action.Name))
                {
                    return invalidName;
                }

                if (Parse(action.Definition) is not { } wanted
                    || wanted.Any(p => p.Key is not ("partition_key" or "sort_key" or "read_capacity" or "write_capacity" or "deletion_protection"))
                    || Keys(wanted) is not { } schema)
                {
                    return definition;
                }

                var create = new CreateTableRequest
                {
                    TableName = action.Name,
                    KeySchema = schema.Schema,
                    AttributeDefinitions = schema.Attributes,
                };
                if (wanted["read_capacity"] is null && wanted["write_capacity"] is null)
                {
                    create.BillingMode = BillingMode.PAY_PER_REQUEST;
                }
                else if (Capacity(wanted) is { } capacity)
                {
                    create.BillingMode = BillingMode.PROVISIONED;
                    create.ProvisionedThroughput = capacity;
                }
                else
                {
                    return definition;
                }

                if (wanted["deletion_protection"] is { } protect)
                {
                    if (Flag(protect) is not { } enabled)
                    {
                        return definition;
                    }

                    create.DeletionProtectionEnabled = enabled;
                }

                return Request(create, action.Name, "CreateTable");
            case ContainerActionKind.DropContainer:
                return DynamoDbObjectId.TryParseTable(action.ObjectId, out table)
                    ? Request(new DeleteTableRequest { TableName = table }, table, "DeleteTable")
                    : DynamoDbErrors.ObjectNotFound;
            case ContainerActionKind.AlterContainer:
                if (!DynamoDbObjectId.TryParseTable(action.ObjectId, out table))
                {
                    return DynamoDbErrors.ObjectNotFound;
                }

                // One setting at a time: each is a request of its own.
                if (Parse(action.Definition) is not { Count: 1 } setting)
                {
                    return definition;
                }

                if (setting["deletion_protection"] is { } value && Flag(value) is { } on)
                {
                    return Request(new UpdateTableRequest { TableName = table, DeletionProtectionEnabled = on }, table, "UpdateTable");
                }

                if (setting["ttl"] is JsonObject ttl && ttl.All(p => p.Key is "attribute" or "enabled")
                    && Text(ttl["attribute"]) is { Length: > 0 and <= 255 } attribute && ttl["enabled"] is { } flag && Flag(flag) is { } enable)
                {
                    return Request(
                        new UpdateTimeToLiveRequest
                        {
                            TableName = table,
                            TimeToLiveSpecification = new TimeToLiveSpecification { AttributeName = attribute, Enabled = enable },
                        },
                        table, "UpdateTimeToLive");
                }

                return definition;
            case ContainerActionKind.CreateIndex:
                if (!DynamoDbObjectId.TryParseTable(action.ObjectId, out table))
                {
                    return DynamoDbErrors.ObjectNotFound;
                }

                if (Parse(action.Definition) is not { } index
                    || index.Any(p => p.Key is not ("name" or "partition_key" or "sort_key" or "read_capacity" or "write_capacity"))
                    || Text(index["name"]) is not { } indexName || !Name().IsMatch(indexName) || Keys(index) is not { } keys)
                {
                    return definition;
                }

                var add = new CreateGlobalSecondaryIndexAction
                {
                    IndexName = indexName,
                    KeySchema = keys.Schema,
                    Projection = new Projection { ProjectionType = ProjectionType.ALL },
                };
                if (index["read_capacity"] is not null || index["write_capacity"] is not null)
                {
                    if (Capacity(index) is not { } throughput)
                    {
                        return definition;
                    }

                    add.ProvisionedThroughput = throughput;
                }

                return Request(
                    new UpdateTableRequest
                    {
                        TableName = table,
                        AttributeDefinitions = keys.Attributes,
                        GlobalSecondaryIndexUpdates = [new GlobalSecondaryIndexUpdate { Create = add }],
                    },
                    table, "UpdateTable");
            case ContainerActionKind.DropIndex:
                var parts = action.ObjectId.Split('/');
                return parts.Length == 4 && parts[2] == "index" && DynamoDbObjectId.TryParseTable(parts[0] + "/" + parts[1], out table)
                    ? Request(
                        new UpdateTableRequest
                        {
                            TableName = table,
                            GlobalSecondaryIndexUpdates =
                            [
                                new GlobalSecondaryIndexUpdate { Delete = new DeleteGlobalSecondaryIndexAction { IndexName = Uri.UnescapeDataString(parts[3]) } },
                            ],
                        },
                        table, "UpdateTable")
                    : DynamoDbErrors.ObjectNotFound;
            default:
                return Error.Unsupported("dynamodb.unsupported", "DynamoDB does not do this.");
        }
    }

    private static DynamoDbRequest Request(object request, string table, string operation)
    {
        // What is shown before confirming: the operation and the fields that are set.
        var node = JsonSerializer.SerializeToNode(request, request.GetType())!.AsObject();
        Prune(node);
        return new DynamoDbRequest(request, table, operation + "\n" + node.ToJsonString(Indented));
    }

    private static void Prune(JsonObject node)
    {
        foreach (var (name, child) in node.ToList())
        {
            if (child is JsonObject inner)
            {
                Prune(inner);
            }
            else if (child is JsonArray array)
            {
                foreach (var item in array.OfType<JsonObject>())
                {
                    Prune(item);
                }
            }

            if (child is null || child is JsonObject { Count: 0 } || child is JsonArray { Count: 0 } || name.StartsWith("IsSet", StringComparison.Ordinal))
            {
                node.Remove(name);
            }
        }
    }

    // {"name":"id","type":"S"} for partition_key and, optionally, sort_key.
    private static (List<KeySchemaElement> Schema, List<AttributeDefinition> Attributes)? Keys(JsonObject wanted)
    {
        var schema = new List<KeySchemaElement>();
        var attributes = new List<AttributeDefinition>();
        foreach (var (field, role) in new[] { ("partition_key", KeyType.HASH), ("sort_key", KeyType.RANGE) })
        {
            if (wanted[field] is null && role == KeyType.RANGE)
            {
                continue;
            }

            if (wanted[field] is not JsonObject key || key.Any(p => p.Key is not ("name" or "type"))
                || Text(key["name"]) is not { Length: > 0 and <= 255 } name || Text(key["type"]) is not ("S" or "N" or "B")
                || attributes.Any(a => a.AttributeName == name))
            {
                return null;
            }

            schema.Add(new KeySchemaElement(name, role));
            attributes.Add(new AttributeDefinition(name, Text(key["type"])));
        }

        return (schema, attributes);
    }

    private static ProvisionedThroughput? Capacity(JsonObject wanted) =>
        wanted["read_capacity"] is JsonValue read && read.TryGetValue<long>(out var reads) && reads is > 0 and <= 40_000
        && wanted["write_capacity"] is JsonValue write && write.TryGetValue<long>(out var writes) && writes is > 0 and <= 40_000
            ? new ProvisionedThroughput(reads, writes)
            : null;

    private static bool? Flag(JsonNode node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > 64 * 1024)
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

    [GeneratedRegex(@"^[A-Za-z0-9_.\-]{3,255}$")]
    private static partial Regex Name();

    /// <summary>A checked action: the SDK request, its table and the text shown before confirming.</summary>
    internal sealed record DynamoDbRequest(object Request, string Table, string Text);
}
