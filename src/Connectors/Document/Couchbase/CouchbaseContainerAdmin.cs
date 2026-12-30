using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Buckets, scopes and collections through the cluster manager, and indexes with SQL++ (ADR-MDA-096, ADR-MDA-100). Every name
/// is checked before it goes into a path or a statement.
/// </summary>
internal sealed partial class CouchbaseContainerAdmin : IContainerAdminProvider
{
    private const int DefaultRamQuota = 100;

    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateDatabase, ContainerActionKind.DropDatabase, ContainerActionKind.CreateSchema,
        ContainerActionKind.DropSchema, ContainerActionKind.CreateContainer, ContainerActionKind.DropContainer,
        ContainerActionKind.CreateIndex, ContainerActionKind.DropIndex,
    };

    public IReadOnlyCollection<DatabaseObjectKind?> TargetsOf(ContainerActionKind kind) => kind switch
    {
        // A collection lives in a scope, not directly in the bucket.
        ContainerActionKind.CreateContainer => [DatabaseObjectKind.Schema],
        ContainerActionKind.DropContainer => [DatabaseObjectKind.Table],
        _ => ContainerActions.DefaultTargets(kind),
    };

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var request = built.Value;
        var command = request.Statement ?? request.Method!.Method + " /" + request.Path
            + (request.Form is null ? string.Empty : "\n" + string.Join("&", request.Form.Select(p => p.Key + "=" + p.Value)));
        IReadOnlyList<ContainerNote> notes = action.Kind == ContainerActionKind.CreateIndex ? [ContainerNote.MayBeSlow] : [];
        return new ContainerPlan(command, notes);
    }

    public Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CouchbaseErrors.Unsupported("this definition"));

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        if (!couchbase.IsOpen)
        {
            return CouchbaseErrors.SessionClosed;
        }

        if (couchbase.ReadOnly)
        {
            return CouchbaseErrors.ReadOnly;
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
        if (request.Statement is not null)
        {
            var run = await CouchbaseHttp.WriteAsync(couchbase.Query, request.Statement, new Dictionary<string, object?>(), cancellationToken).ConfigureAwait(false);
            return run.IsFailure ? run.Error! : Unit.Value;
        }

        return await CouchbaseHttp.WriteAsync(couchbase.Management, request.Method!, request.Path!, request.Form, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks an action and writes its request; pure.</summary>
    internal static Result<CouchbaseRequest> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var invalidName = Error.Validation("couchbase.name_invalid", "The name is not valid: letters, digits, _ - and %, not starting with _ or %.");
        var definition = Error.Validation("couchbase.definition_invalid", "Write the definition as one JSON object with the expected fields.");
        string bucket;
        string scope;
        string collection;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
                if (action.Name is null || !BucketName().IsMatch(action.Name))
                {
                    return Error.Validation("couchbase.name_invalid", "A bucket name takes up to 100 letters, digits and _ - . %, starting with a letter or digit.");
                }

                var quota = DefaultRamQuota;
                if (!string.IsNullOrWhiteSpace(action.Definition))
                {
                    if (Parse(action.Definition) is not { } options || options.Any(p => p.Key != "ramQuotaMB")
                        || options["ramQuotaMB"] is not JsonValue value || !value.TryGetValue(out quota) || quota is < 100 or > 1_048_576)
                    {
                        return Error.Validation("couchbase.definition_invalid", "Write {\"ramQuotaMB\": 100} with 100 MB or more.");
                    }
                }

                return new CouchbaseRequest(HttpMethod.Post, "pools/default/buckets", Form(
                    ("name", action.Name), ("bucketType", "couchbase"), ("ramQuota", quota.ToString(CultureInfo.InvariantCulture))), null);
            case ContainerActionKind.DropDatabase:
                return CouchbaseObjectId.TryParseBucket(action.ObjectId, out bucket) && BucketName().IsMatch(bucket)
                    ? new CouchbaseRequest(HttpMethod.Delete, "pools/default/buckets/" + Uri.EscapeDataString(bucket), null, null)
                    : CouchbaseErrors.ObjectNotFound;
            case ContainerActionKind.CreateSchema:
                if (!CouchbaseObjectId.TryParseBucket(action.ObjectId, out bucket) || !BucketName().IsMatch(bucket))
                {
                    return CouchbaseErrors.ObjectNotFound;
                }

                return action.Name is not null && PartName().IsMatch(action.Name)
                    ? new CouchbaseRequest(HttpMethod.Post, ScopesPath(bucket), Form(("name", action.Name)), null)
                    : invalidName;
            case ContainerActionKind.DropSchema:
                return CouchbaseObjectId.TryParseScope(action.ObjectId, out bucket, out scope) && BucketName().IsMatch(bucket) && PartName().IsMatch(scope)
                    ? new CouchbaseRequest(HttpMethod.Delete, ScopesPath(bucket) + "/" + Uri.EscapeDataString(scope), null, null)
                    : Error.Unsupported("couchbase.unsupported", "This scope cannot be removed.");
            case ContainerActionKind.CreateContainer:
                if (!CouchbaseObjectId.TryParseScope(action.ObjectId, out bucket, out scope) || !BucketName().IsMatch(bucket)
                    || !(scope == "_default" || PartName().IsMatch(scope)))
                {
                    return CouchbaseErrors.ObjectNotFound;
                }

                return action.Name is not null && PartName().IsMatch(action.Name)
                    ? new CouchbaseRequest(HttpMethod.Post, ScopesPath(bucket) + "/" + Uri.EscapeDataString(scope) + "/collections", Form(("name", action.Name)), null)
                    : invalidName;
            case ContainerActionKind.DropContainer:
                return CouchbaseObjectId.TryParseCollection(action.ObjectId, out bucket, out scope, out collection) && BucketName().IsMatch(bucket)
                    && (scope == "_default" || PartName().IsMatch(scope)) && PartName().IsMatch(collection)
                        ? new CouchbaseRequest(HttpMethod.Delete, ScopesPath(bucket) + "/" + Uri.EscapeDataString(scope) + "/collections/" + Uri.EscapeDataString(collection), null, null)
                        : Error.Unsupported("couchbase.unsupported", "This collection cannot be removed.");
            case ContainerActionKind.CreateIndex:
                if (!CouchbaseObjectId.TryParseCollection(action.ObjectId, out bucket, out scope, out collection))
                {
                    return CouchbaseErrors.ObjectNotFound;
                }

                return Index(action.Definition, CouchbaseObjectId.Keyspace(bucket, scope, collection)) is { } create
                    ? new CouchbaseRequest(null, null, null, create)
                    : definition;
            case ContainerActionKind.DropIndex:
                var parts = action.ObjectId.Split('/');
                if (parts.Length != 6 || parts[4] != "index"
                    || !CouchbaseObjectId.TryParseCollection(string.Join('/', parts.Take(4)), out bucket, out scope, out collection))
                {
                    return CouchbaseErrors.ObjectNotFound;
                }

                return new CouchbaseRequest(null, null, null,
                    $"DROP INDEX {CouchbaseObjectId.Quote(Uri.UnescapeDataString(parts[5]))} ON {CouchbaseObjectId.Keyspace(bucket, scope, collection)}");
            default:
                return Error.Unsupported("couchbase.unsupported", "Couchbase does not do this.");
        }
    }

    // {"name":"x","fields":["a","b.c"]} or {"name":"x","primary":true}.
    private static string? Index(string? definition, string keyspace)
    {
        if (Parse(definition) is not { } wanted || wanted.Any(p => p.Key is not ("name" or "fields" or "primary"))
            || wanted["name"] is not JsonValue nameValue || !nameValue.TryGetValue<string>(out var name) || !IndexName().IsMatch(name))
        {
            return null;
        }

        if (wanted["primary"] is JsonValue primary)
        {
            return primary.TryGetValue<bool>(out var yes) && yes && wanted["fields"] is null
                ? $"CREATE PRIMARY INDEX {CouchbaseObjectId.Quote(name)} ON {keyspace}"
                : null;
        }

        if (wanted["fields"] is not JsonArray { Count: > 0 } fields)
        {
            return null;
        }

        var keys = new List<string>();
        foreach (var item in fields)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var field)
                || field.Split('.').Any(p => p.Length == 0))
            {
                return null;
            }

            keys.Add(string.Join('.', field.Split('.').Select(CouchbaseObjectId.Quote)));
        }

        return $"CREATE INDEX {CouchbaseObjectId.Quote(name)} ON {keyspace}({string.Join(", ", keys)})";
    }

    private static string ScopesPath(string bucket) => "pools/default/buckets/" + Uri.EscapeDataString(bucket) + "/scopes";

    private static KeyValuePair<string, string>[] Form(params (string Key, string Value)[] fields) =>
        [.. fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))];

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

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.%\-]{0,99}$")]
    private static partial Regex BucketName();

    [GeneratedRegex(@"^[A-Za-z0-9\-][A-Za-z0-9_%\-]{0,250}$")]
    private static partial Regex PartName();

    [GeneratedRegex(@"^#?[A-Za-z][A-Za-z0-9_#\-]{0,127}$")]
    private static partial Regex IndexName();

    /// <summary>One checked action: a management request or a SQL++ statement.</summary>
    internal sealed record CouchbaseRequest(HttpMethod? Method, string? Path, IReadOnlyList<KeyValuePair<string, string>>? Form, string? Statement);
}
