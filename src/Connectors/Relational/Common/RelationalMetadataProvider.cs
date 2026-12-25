using System.Data.Common;
using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Metadata provider over an <see cref="AdoNetSession"/>: connectors load the children of a node
/// from their catalog; this base filters, searches and pages them (the continuation token is the
/// offset of the next item).
/// </summary>
public abstract class RelationalMetadataProvider : IMetadataProvider
{
    /// <summary>Largest page returned in one call.</summary>
    public const int MaxPageSize = 10_001;

    /// <summary>Creates the provider for the sessions of <paramref name="provider"/>.</summary>
    protected RelationalMetadataProvider(AdoNetProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        Provider = provider;
    }

    /// <summary>The provider whose sessions this metadata provider accepts.</summary>
    protected AdoNetProvider Provider { get; }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session,
        MetadataQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, Provider))
        {
            return Provider.SessionMismatch;
        }

        RelationalObjectId? parent = null;
        if (query.ParentId is not null && !RelationalObjectId.TryParse(query.ParentId, out parent))
        {
            return Provider.ObjectNotFound;
        }

        var offset = 0;
        if (query.ContinuationToken is not null
            && (!int.TryParse(query.ContinuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
        {
            return Provider.InvalidContinuation;
        }

        // A kind asked of a schema or database may be a folder of its own, read only on request, never among its children.
        var folder = query.Kind is { } asked && HasFolder(parent, asked) ? query.Kind : null;
        var loaded = await ReadAsync(
            adoNet,
            (connection, transaction, token) => folder is { } own
                ? LoadFolderAsync(connection, transaction, parent, own, token)
                : LoadChildrenAsync(connection, transaction, parent, token),
            cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded;
        }

        IEnumerable<DatabaseObject> items = loaded.Value;
        if (query.Kind is { } kind)
        {
            items = items.Where(o => o.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            items = items.Where(o => o.Name.Contains(query.SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return items.Skip(offset).Take(Math.Clamp(query.PageSize, 1, MaxPageSize)).ToArray();
    }

    /// <inheritdoc />
    public async Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken)
    {
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, Provider))
        {
            return Provider.SessionMismatch;
        }

        if (!RelationalObjectId.TryParse(objectId, out var id))
        {
            return Provider.ObjectNotFound;
        }

        return await ReadAsync(
            adoNet,
            (connection, transaction, token) => GetCreateScriptCoreAsync(connection, transaction, id, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads every child of <paramref name="parent"/>, or the roots when it is null. Unknown parents yield an empty list.</summary>
    protected abstract Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken);

    /// <summary>
    /// Whether <paramref name="container"/> (<c>null</c> is the root) has a folder of <paramref name="kind"/> read on its own.
    /// By default the indexes and the triggers of the tables of a schema.
    /// </summary>
    protected virtual bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.Trigger && container is { Kind: DatabaseObjectKind.Schema, Parts.Count: 1 };

    /// <summary>The objects of a folder of <paramref name="kind"/>. Called only when <see cref="HasFolder"/> is true.</summary>
    protected virtual Task<Result<IReadOnlyList<DatabaseObject>>> LoadFolderAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? container,
        DatabaseObjectKind kind,
        CancellationToken cancellationToken) =>
        kind switch
        {
            DatabaseObjectKind.Index => LoadIndexesAsync(connection, transaction, container, cancellationToken),
            DatabaseObjectKind.Trigger => LoadTriggersAsync(connection, transaction, container, cancellationToken),
            _ => Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success([])),
        };

    /// <summary>
    /// The triggers of every table of <paramref name="container"/>, the same ones listed under each table, built with
    /// <see cref="TriggerNode"/>. A connector that declares no folder of triggers keeps the empty list.
    /// </summary>
    protected virtual Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? container,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success([]));

    /// <summary>
    /// The indexes of every table of <paramref name="container"/>, the same ones <see cref="LoadChildrenAsync"/> lists under each
    /// table, built with <see cref="IndexNode"/>. Called only when <see cref="HasFolder"/> is true for indexes.
    /// </summary>
    protected abstract Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? container,
        CancellationToken cancellationToken);

    /// <summary>Builds the create script of an object.</summary>
    protected abstract Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken);

    /// <summary>Says which of the constraints in <paramref name="items"/> are foreign keys, so the explorer shows them apart.</summary>
    protected static void MarkForeignKeys(List<DatabaseObject> items, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(items);
        var foreign = names.ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Kind == DatabaseObjectKind.Constraint && foreign.Contains(items[i].Name))
            {
                items[i] = items[i] with { Properties = new Dictionary<string, string?>(items[i].Properties) { [DatabaseObject.ConstraintTypeProperty] = "FK" } };
            }
        }
    }

    /// <summary>Creates the object of an index of <paramref name="relation"/>: the same under the table and in the folder of indexes.</summary>
    protected static DatabaseObject IndexNode(RelationalObjectId relation, string name, string? schema)
    {
        ArgumentNullException.ThrowIfNull(relation);
        var node = Node(RelationalObjectId.Create(DatabaseObjectKind.Index, [.. relation.Parts, name]), name, relation, schema);
        return node with { Properties = new Dictionary<string, string?>(node.Properties) { [DatabaseObject.TableProperty] = relation.Parts[^1] } };
    }

    /// <summary>Creates the object of a trigger of <paramref name="relation"/>: the same under the table and in the folder of triggers.</summary>
    protected static DatabaseObject TriggerNode(RelationalObjectId relation, string name, string? schema)
    {
        ArgumentNullException.ThrowIfNull(relation);
        var node = Node(RelationalObjectId.Create(DatabaseObjectKind.Trigger, [.. relation.Parts, name]), name, relation, schema);
        return node with { Properties = new Dictionary<string, string?>(node.Properties) { [DatabaseObject.TableProperty] = relation.Parts[^1] } };
    }

    /// <summary>The same object marked as a foreign table (<see cref="DatabaseObject.ForeignProperty"/>).</summary>
    protected static DatabaseObject Foreign(DatabaseObject table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return table with { Properties = new Dictionary<string, string?>(table.Properties) { [DatabaseObject.ForeignProperty] = "true" } };
    }

    /// <summary>Creates a metadata object.</summary>
    protected static DatabaseObject Node(
        RelationalObjectId id,
        string name,
        RelationalObjectId? parent,
        string? schema,
        string? dataType = null,
        bool? isNullable = null,
        bool? isPrimaryKey = null,
        bool rowKey = false)
    {
        ArgumentNullException.ThrowIfNull(id);
        var properties = new Dictionary<string, string?>();
        if (rowKey)
        {
            // A column of the unique, non-null index that identifies the rows of a table without primary key (ADR-MDA-021).
            properties[DatabaseObject.RowKeyProperty] = "true";
        }

        return new DatabaseObject(id.Value, name, id.Kind, parent?.Value, schema, dataType, isNullable, isPrimaryKey, dataType, properties);
    }

    /// <summary>Runs a catalog query with bound parameters and maps each row.</summary>
    protected async Task<List<T>> QueryAsync<T>(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        Func<DbDataReader, T> map,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(map);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.CommandTimeout = AdoNetProvider.DefaultTimeoutSeconds;
        Provider.ConfigureCommand(command);
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = Provider.ParameterName(name);
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <summary>Reads a nullable string column.</summary>
    protected static string? NullableString(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    // Catalog reads change nothing, so one that lost the connection runs again on a new one; a user's command never does.
    private static async Task<Result<T>> ReadAsync<T>(
        AdoNetSession session, Func<DbConnection, DbTransaction?, CancellationToken, Task<Result<T>>> read, CancellationToken cancellationToken)
    {
        var result = await session.RunAsync(read, cancellationToken).ConfigureAwait(false);
        return result.IsFailure && !result.IsCancelled && result.Error.Category == ErrorCategory.Network
            ? await session.RunAsync(read, cancellationToken).ConfigureAwait(false)
            : result;
    }
}
