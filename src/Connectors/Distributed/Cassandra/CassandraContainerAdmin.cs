using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Keyspaces, tables and secondary indexes (ADR-MDA-096, ADR-MDA-101). The definition is JSON, never CQL: every name is quoted
/// and every type and number is checked before one statement is written.
/// </summary>
internal sealed partial class CassandraContainerAdmin : IContainerAdminProvider
{
    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateDatabase, ContainerActionKind.DropDatabase, ContainerActionKind.CreateContainer,
        ContainerActionKind.DropContainer, ContainerActionKind.EmptyContainer, ContainerActionKind.AlterContainer,
        ContainerActionKind.CreateIndex, ContainerActionKind.DropIndex,
    };

    public IReadOnlyCollection<DatabaseObjectKind?> TargetsOf(ContainerActionKind kind) => kind switch
    {
        ContainerActionKind.DropContainer or ContainerActionKind.EmptyContainer => [DatabaseObjectKind.Table],
        ContainerActionKind.AlterContainer => [DatabaseObjectKind.Catalog, DatabaseObjectKind.Table],
        _ => ContainerActions.DefaultTargets(kind),
    };

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        IReadOnlyList<ContainerNote> notes = action.Kind == ContainerActionKind.CreateIndex ? [ContainerNote.MayBeSlow] : [];
        return new ContainerPlan(built.Value, notes);
    }

    public Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CassandraErrors.Unsupported("this definition"));

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        if (session is not CassandraSession cassandra)
        {
            return CassandraErrors.SessionMismatch;
        }

        if (!cassandra.IsOpen)
        {
            return CassandraErrors.SessionClosed;
        }

        if (cassandra.ReadOnly)
        {
            return CassandraErrors.ReadOnly;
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

        var written = await CassandraWrites.WriteAsync(cassandra, built.Value, [], cancellationToken).ConfigureAwait(false);
        return written.IsFailure ? written.Error! : Unit.Value;
    }

    /// <summary>Checks an action and writes its statement; pure.</summary>
    internal static Result<string> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var invalidName = Error.Validation("cassandra.name_invalid", "A new name takes letters, digits and _, starting with a letter, up to 48.");
        var definition = Error.Validation("cassandra.definition_invalid", "Write the definition as one JSON object with the expected fields.");
        string keyspace;
        string table;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
                if (action.Name is null || !NewName().IsMatch(action.Name))
                {
                    return invalidName;
                }

                return Replication(Parse(action.Definition)) is { } replication
                    ? $"CREATE KEYSPACE {CassandraWrites.Quote(action.Name)} WITH replication = {replication}"
                    : definition;
            case ContainerActionKind.DropDatabase:
                return CassandraObjectId.TryParseKeyspace(action.ObjectId, out keyspace) && !IsSystem(keyspace)
                    ? "DROP KEYSPACE " + CassandraWrites.Quote(keyspace)
                    : Error.Unsupported("cassandra.unsupported", "This keyspace cannot be removed.");
            case ContainerActionKind.CreateContainer:
                if (!CassandraObjectId.TryParseKeyspace(action.ObjectId, out keyspace) || IsSystem(keyspace))
                {
                    return CassandraErrors.ObjectNotFound;
                }

                if (action.Name is null || !NewName().IsMatch(action.Name))
                {
                    return invalidName;
                }

                return Columns(Parse(action.Definition)) is { } body
                    ? $"CREATE TABLE {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(action.Name)} {body}"
                    : definition;
            case ContainerActionKind.DropContainer:
                return TryTable(action.ObjectId, out keyspace, out table)
                    ? $"DROP TABLE {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(table)}"
                    : CassandraErrors.ObjectNotFound;
            case ContainerActionKind.EmptyContainer:
                return TryTable(action.ObjectId, out keyspace, out table)
                    ? $"TRUNCATE TABLE {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(table)}"
                    : CassandraErrors.ObjectNotFound;
            case ContainerActionKind.AlterContainer:
                if (CassandraObjectId.TryParseKeyspace(action.ObjectId, out keyspace))
                {
                    if (IsSystem(keyspace))
                    {
                        return CassandraErrors.ObjectNotFound;
                    }

                    return Replication(Parse(action.Definition)) is { } changed
                        ? $"ALTER KEYSPACE {CassandraWrites.Quote(keyspace)} WITH replication = {changed}"
                        : definition;
                }

                if (!TryTable(action.ObjectId, out keyspace, out table))
                {
                    return CassandraErrors.ObjectNotFound;
                }

                return Alteration(Parse(action.Definition)) is { } clause
                    ? $"ALTER TABLE {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(table)} {clause}"
                    : definition;
            case ContainerActionKind.CreateIndex:
                if (!TryTable(action.ObjectId, out keyspace, out table))
                {
                    return CassandraErrors.ObjectNotFound;
                }

                if (Parse(action.Definition) is not { } index || index.Any(p => p.Key is not ("name" or "column"))
                    || Text(index["name"]) is not { } indexName || !NewName().IsMatch(indexName)
                    || Text(index["column"]) is not { Length: > 0 } column)
                {
                    return definition;
                }

                return $"CREATE INDEX {CassandraWrites.Quote(indexName)} ON {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(table)} ({CassandraWrites.Quote(column)})";
            case ContainerActionKind.DropIndex:
                var parts = action.ObjectId.Split('/');
                return parts.Length == 5 && parts[3] == "index" && TryTable(string.Join('/', parts.Take(3)), out keyspace, out table)
                    ? $"DROP INDEX {CassandraWrites.Quote(keyspace)}.{CassandraWrites.Quote(Uri.UnescapeDataString(parts[4]))}"
                    : CassandraErrors.ObjectNotFound;
            default:
                return Error.Unsupported("cassandra.unsupported", "Cassandra does not do this.");
        }
    }

    private static bool IsSystem(string keyspace) => keyspace.StartsWith("system", StringComparison.Ordinal);

    private static bool TryTable(string objectId, out string keyspace, out string table) =>
        CassandraObjectId.TryParseRelation(objectId, out var kind, out keyspace, out table)
        && kind == DatabaseObjectKind.Table && !IsSystem(keyspace);

    // {"class":"SimpleStrategy","replication_factor":1} or {"class":"NetworkTopologyStrategy","dc1":3}.
    private static string? Replication(JsonObject? wanted)
    {
        if (wanted is null || Text(wanted["class"]) is not ("SimpleStrategy" or "NetworkTopologyStrategy") || wanted.Count < 2)
        {
            return null;
        }

        var text = new StringBuilder("{'class': '").Append(Text(wanted["class"])).Append('\'');
        foreach (var (name, value) in wanted.Where(p => p.Key != "class"))
        {
            if (!DataCenter().IsMatch(name) || value is not JsonValue number || !number.TryGetValue<int>(out var factor) || factor is < 0 or > 100)
            {
                return null;
            }

            text.Append(", '").Append(name).Append("': ").Append(factor);
        }

        return text.Append('}').ToString();
    }

    // {"columns":{"id":"uuid"},"partition_key":["id"],"clustering_key":[]}.
    private static string? Columns(JsonObject? wanted)
    {
        if (wanted is null || wanted.Any(p => p.Key is not ("columns" or "partition_key" or "clustering_key"))
            || wanted["columns"] is not JsonObject { Count: > 0 } columns
            || Names(wanted["partition_key"]) is not { Count: > 0 } partition
            || (wanted["clustering_key"] is not null && Names(wanted["clustering_key"]) is null))
        {
            return null;
        }

        var clustering = Names(wanted["clustering_key"]) ?? [];
        if (partition.Concat(clustering).Any(k => !columns.ContainsKey(k)))
        {
            return null;
        }

        var parts = new List<string>();
        foreach (var (name, type) in columns)
        {
            if (!NewName().IsMatch(name) || Text(type) is not { } cql || !IsType(cql))
            {
                return null;
            }

            parts.Add(CassandraWrites.Quote(name) + " " + cql);
        }

        var key = "(" + string.Join(", ", partition.Select(CassandraWrites.Quote)) + ")"
            + string.Concat(clustering.Select(c => ", " + CassandraWrites.Quote(c)));
        return $"({string.Join(", ", parts)}, PRIMARY KEY ({key}))";
    }

    // {"add":{"name":"text"}} or {"drop":["name"]}: one kind of change at a time.
    private static string? Alteration(JsonObject? wanted)
    {
        if (wanted is not { Count: 1 })
        {
            return null;
        }

        if (wanted["add"] is JsonObject { Count: > 0 } add)
        {
            var parts = new List<string>();
            foreach (var (name, type) in add)
            {
                if (!NewName().IsMatch(name) || Text(type) is not { } cql || !IsType(cql))
                {
                    return null;
                }

                parts.Add(CassandraWrites.Quote(name) + " " + cql);
            }

            return "ADD (" + string.Join(", ", parts) + ")";
        }

        return Names(wanted["drop"]) is { Count: > 0 } drop
            ? "DROP (" + string.Join(", ", drop.Select(CassandraWrites.Quote)) + ")"
            : null;
    }

    // A type is words with optional <...>; a comma outside the brackets would start another column.
    private static bool IsType(string type)
    {
        if (!TypeText().IsMatch(type))
        {
            return false;
        }

        var depth = 0;
        foreach (var c in type)
        {
            depth += c == '<' ? 1 : c == '>' ? -1 : 0;
            if (depth < 0 || (depth == 0 && c == ','))
            {
                return false;
            }
        }

        return depth == 0;
    }

    private static List<string>? Names(JsonNode? node)
    {
        if (node is not JsonArray array)
        {
            return null;
        }

        var names = array.Select(Text).ToList();
        return names.All(n => !string.IsNullOrEmpty(n)) ? [.. names.Select(n => n!)] : null;
    }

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

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,47}$")]
    private static partial Regex NewName();

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,100}$")]
    private static partial Regex DataCenter();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_<>, ]{0,199}$")]
    private static partial Regex TypeText();
}
