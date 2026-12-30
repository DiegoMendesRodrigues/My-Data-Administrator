using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Databases, containers, indexing policy and manual throughput (ADR-MDA-096, ADR-MDA-103). A new container gets 400 RU/s
/// manual unless the definition says it is serverless.
/// </summary>
internal sealed class CosmosDbContainerAdmin : IContainerAdminProvider
{
    private const int DefaultThroughput = 400;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateDatabase, ContainerActionKind.DropDatabase, ContainerActionKind.CreateContainer,
        ContainerActionKind.DropContainer, ContainerActionKind.AlterContainer,
    };

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var request = built.Value;
        var text = new StringBuilder(action.Kind.ToString()).Append(' ').Append(request.Database);
        if (request.Container is not null)
        {
            text.Append('/').Append(request.Container);
        }

        if (request.PartitionKey is not null)
        {
            text.Append("\npartition key: ").Append(request.PartitionKey);
        }

        if (request.Throughput is { } throughput)
        {
            text.Append(CultureInfo.InvariantCulture, $"\nthroughput: {throughput} RU/s");
        }

        if (request.Policy is not null)
        {
            text.Append('\n').Append(request.Policy.ToJsonString(Indented));
        }

        IReadOnlyList<ContainerNote> notes = request.Policy is null ? [] : [ContainerNote.MayBeSlow];
        return new ContainerPlan(text.ToString(), notes);
    }

    public async Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        if (!CosmosDbObjectId.TryParseContainer(action.ObjectId, out var database, out var container))
        {
            return CosmosDbErrors.ObjectNotFound;
        }

        try
        {
            using var response = await cosmos.Client.GetContainer(database, container)
                .ReadContainerStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return CosmosDbErrors.FromStatus(response.StatusCode, response.ErrorMessage);
            }

            var node = await JsonNode.ParseAsync(response.Content, cancellationToken: cancellationToken).ConfigureAwait(false);
            return new JsonObject { ["indexingPolicy"] = node!["indexingPolicy"]?.DeepClone() ?? new JsonObject() }.ToJsonString(Indented);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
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

        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var request = built.Value;
        var database = cosmos.Client.GetDatabase(request.Database);
        try
        {
            switch (action.Kind)
            {
                case ContainerActionKind.CreateDatabase:
                    using (var created = await cosmos.Client.CreateDatabaseStreamAsync(
                               new DatabaseProperties(request.Database), cancellationToken: cancellationToken).ConfigureAwait(false))
                    {
                        return Outcome(created.StatusCode, created.ErrorMessage);
                    }

                case ContainerActionKind.DropDatabase:
                    using (var dropped = await database.DeleteStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
                    {
                        return Outcome(dropped.StatusCode, dropped.ErrorMessage);
                    }

                case ContainerActionKind.CreateContainer:
                    using (var added = await database.CreateContainerStreamAsync(
                               new ContainerProperties(request.Container!, request.PartitionKey!), request.Throughput,
                               cancellationToken: cancellationToken).ConfigureAwait(false))
                    {
                        return Outcome(added.StatusCode, added.ErrorMessage);
                    }

                case ContainerActionKind.DropContainer:
                    using (var removed = await database.GetContainer(request.Container!)
                               .DeleteContainerStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
                    {
                        return Outcome(removed.StatusCode, removed.ErrorMessage);
                    }

                default:
                    var container = database.GetContainer(request.Container!);
                    if (request.Throughput is { } throughput)
                    {
                        await container.ReplaceThroughputAsync(throughput, cancellationToken: cancellationToken).ConfigureAwait(false);
                        return Unit.Value;
                    }

                    return await ReplacePolicyAsync(container, request.Policy!, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (CosmosException ex)
        {
            return Outcome(ex.StatusCode, ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    // The whole container is replaced, so what was read is sent back with only the policy changed, guarded by its ETag.
    private static async Task<Result<Unit>> ReplacePolicyAsync(Container container, JsonObject policy, CancellationToken cancellationToken)
    {
        using var current = await container.ReadContainerStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!current.IsSuccessStatusCode)
        {
            return CosmosDbErrors.FromStatus(current.StatusCode, current.ErrorMessage);
        }

        var node = (await JsonNode.ParseAsync(current.Content, cancellationToken: cancellationToken).ConfigureAwait(false))!.AsObject();
        var (properties, etag) = WithPolicy(node, policy);
        using var replaced = await container.ReplaceContainerStreamAsync(
            properties, new ContainerRequestOptions { IfMatchEtag = etag }, cancellationToken).ConfigureAwait(false);
        return replaced.StatusCode == HttpStatusCode.PreconditionFailed ? ItemEditErrors.Conflict : Outcome(replaced.StatusCode, replaced.ErrorMessage);
    }

    /// <summary>
    /// The container as it was read, with only the indexing policy changed: a replace drops whatever is left out (computed
    /// properties, analytical store, geospatial and conflict settings), so everything is read back into the SDK type. Pure.
    /// </summary>
    internal static (ContainerProperties Properties, string? ETag) WithPolicy(JsonObject read, JsonObject policy)
    {
        var node = (JsonObject)read.DeepClone();
        node["indexingPolicy"] = policy.DeepClone();
        var properties = Newtonsoft.Json.JsonConvert.DeserializeObject<ContainerProperties>(
            node.ToJsonString(), new Newtonsoft.Json.JsonSerializerSettings { DateParseHandling = Newtonsoft.Json.DateParseHandling.None })!;
        return (properties, read["_etag"]?.GetValue<string>());
    }

    private static Result<Unit> Outcome(HttpStatusCode status, string? message) => (int)status switch
    {
        >= 200 and < 300 => Unit.Value,
        409 => ItemEditErrors.Rejected("an object with this name already exists."),
        408 => ItemEditErrors.ResultUnknown,
        >= 400 and < 500 => ItemEditErrors.Rejected(CosmosDbErrors.FromStatus(status, message).Message),
        _ => ItemEditErrors.ResultUnknown,
    };

    /// <summary>Checks an action; pure.</summary>
    internal static Result<CosmosDbRequest> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var invalidName = Error.Validation("cosmosdb.name_invalid", "A name takes up to 255 characters, without / \\ # ? or a space at the end.");
        var definition = Error.Validation("cosmosdb.definition_invalid", "Write the definition as one JSON object with the expected fields.");
        string database;
        string container;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
                return IsName(action.Name) ? new CosmosDbRequest(action.Name!, null, null, null, null) : invalidName;
            case ContainerActionKind.DropDatabase:
                return CosmosDbObjectId.TryParseDatabase(action.ObjectId, out database)
                    ? new CosmosDbRequest(database, null, null, null, null)
                    : CosmosDbErrors.ObjectNotFound;
            case ContainerActionKind.CreateContainer:
                if (!CosmosDbObjectId.TryParseDatabase(action.ObjectId, out database))
                {
                    return CosmosDbErrors.ObjectNotFound;
                }

                if (!IsName(action.Name))
                {
                    return invalidName;
                }

                if (Parse(action.Definition) is not { } wanted || wanted.Any(p => p.Key is not ("partition_key" or "throughput" or "serverless"))
                    || wanted["partition_key"] is not JsonValue keyValue || !keyValue.TryGetValue<string>(out var path)
                    || path.Length < 2 || path[0] != '/' || path.EndsWith('/'))
                {
                    return definition;
                }

                var serverless = false;
                if (wanted["serverless"] is { } flag && (flag is not JsonValue f || !f.TryGetValue(out serverless)))
                {
                    return definition;
                }

                int? throughput = serverless ? null : DefaultThroughput;
                if (wanted["throughput"] is { } requested)
                {
                    if (serverless || Throughput(requested) is not { } value)
                    {
                        return definition;
                    }

                    throughput = value;
                }

                return new CosmosDbRequest(database, action.Name, path, throughput, null);
            case ContainerActionKind.DropContainer:
                return CosmosDbObjectId.TryParseContainer(action.ObjectId, out database, out container)
                    ? new CosmosDbRequest(database, container, null, null, null)
                    : CosmosDbErrors.ObjectNotFound;
            case ContainerActionKind.AlterContainer:
                if (!CosmosDbObjectId.TryParseContainer(action.ObjectId, out database, out container))
                {
                    return CosmosDbErrors.ObjectNotFound;
                }

                if (Parse(action.Definition) is not { Count: 1 } setting)
                {
                    return definition;
                }

                if (setting["throughput"] is { } changed && Throughput(changed) is { } units)
                {
                    return new CosmosDbRequest(database, container, null, units, null);
                }

                return setting["indexingPolicy"] is JsonObject { Count: > 0 } policy
                    ? new CosmosDbRequest(database, container, null, null, policy)
                    : definition;
            default:
                return Error.Unsupported("cosmosdb.unsupported", "Cosmos DB does not do this.");
        }
    }

    private static int? Throughput(JsonNode node) =>
        node is JsonValue value && value.TryGetValue<int>(out var units) && units is >= 400 and <= 1_000_000 && units % 100 == 0
            ? units
            : null;

    private static bool IsName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && !name.EndsWith(' ')
        && name.IndexOfAny(['/', '\\', '#', '?']) < 0 && name is not ("." or "..");

    private static JsonObject? Parse(string? text) => JsonText.ParseObject(text, 256 * 1024);

    /// <summary>One checked action.</summary>
    internal sealed record CosmosDbRequest(string Database, string? Container, string? PartitionKey, int? Throughput, JsonObject? Policy);
}
