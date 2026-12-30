using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>What an action on a container does: a database, a collection or table, an index or a view (ADR-MDA-096).</summary>
public enum ContainerActionKind
{
    /// <summary>Creates a database, with its first collection where the server needs one.</summary>
    CreateDatabase,

    /// <summary>Removes a database with everything in it.</summary>
    DropDatabase,

    /// <summary>Creates a collection, bucket or table.</summary>
    CreateContainer,

    /// <summary>Removes a collection, bucket, table or view.</summary>
    DropContainer,

    /// <summary>Renames a collection or table.</summary>
    RenameContainer,

    /// <summary>Removes every item of a container and keeps it.</summary>
    EmptyContainer,

    /// <summary>Creates an index.</summary>
    CreateIndex,

    /// <summary>Removes an index.</summary>
    DropIndex,

    /// <summary>Creates a view.</summary>
    CreateView,

    /// <summary>Changes the definition of a view.</summary>
    EditView,

    /// <summary>Changes the validation rules of a collection.</summary>
    EditValidator,

    /// <summary>Create a scope (schema) inside a bucket.</summary>
    CreateSchema,

    /// <summary>Remove a scope with its collections.</summary>
    DropSchema,

    /// <summary>Change the structure of a table or the replication of a keyspace.</summary>
    AlterContainer,
}

/// <summary>One action on a container.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="ObjectId">Object of the explorer it acts on; empty for the server.</param>
public sealed record ContainerAction(ContainerActionKind Kind, string ObjectId)
{
    /// <summary>Name of the new database, collection, index or view; the new name in a rename.</summary>
    public string? Name { get; init; }

    /// <summary>JSON: the keys and options of an index, the source and pipeline of a view or the rules of a validator.</summary>
    public string? Definition { get; init; }
}

/// <summary>What the user is warned about before an action.</summary>
public enum ContainerNote
{
    /// <summary>The definition runs on the server.</summary>
    ServerSideLogic,

    /// <summary>It can take long on a large container.</summary>
    MayBeSlow,

    /// <summary>The provider may charge for it.</summary>
    Paid,
}

/// <summary>What an action will send, for the preview.</summary>
/// <param name="Command">The command in a readable form; never a credential.</param>
/// <param name="Notes">Warnings.</param>
public sealed record ContainerPlan(string Command, IReadOnlyList<ContainerNote> Notes);

/// <summary>Administers containers and indexes of a non-relational database (ADR-MDA-096).</summary>
public interface IContainerAdminProvider
{
    /// <summary>The actions this server offers.</summary>
    IReadOnlySet<ContainerActionKind> Actions { get; }

    /// <summary>The kinds of object an action applies to; <c>null</c> stands for the server.</summary>
    IReadOnlyCollection<DatabaseObjectKind?> TargetsOf(ContainerActionKind kind) => ContainerActions.DefaultTargets(kind);

    /// <summary>The current definition of a view or validator, to edit it.</summary>
    Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken);

    /// <summary>Checks an action and describes it; touches no server.</summary>
    Result<ContainerPlan> Plan(ContainerAction action);

    /// <summary>Sends the action once. Errors use <see cref="ItemEditErrors"/>; after the send, silence means unknown.</summary>
    Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken);
}

/// <summary>What every connector's actions mean, decided in one place and never by a connector (ADR-MDA-096).</summary>
public static class ContainerActions
{
    /// <summary>The capability an action needs.</summary>
    public static string CapabilityOf(ContainerActionKind kind) =>
        kind is ContainerActionKind.CreateIndex or ContainerActionKind.DropIndex
            ? CapabilityKeys.IndexAdmin
            : CapabilityKeys.ContainerAdmin;

    /// <summary>Where an action applies when a connector does not say otherwise.</summary>
    public static IReadOnlyCollection<DatabaseObjectKind?> DefaultTargets(ContainerActionKind kind) => kind switch
    {
        ContainerActionKind.CreateDatabase => [null],
        ContainerActionKind.DropDatabase or ContainerActionKind.CreateContainer or ContainerActionKind.CreateView =>
            [DatabaseObjectKind.Catalog],
        ContainerActionKind.DropContainer => [DatabaseObjectKind.Table, DatabaseObjectKind.Collection, DatabaseObjectKind.View],
        ContainerActionKind.CreateSchema => [DatabaseObjectKind.Catalog],
        ContainerActionKind.DropSchema => [DatabaseObjectKind.Schema],
        ContainerActionKind.EditView => [DatabaseObjectKind.View],
        ContainerActionKind.DropIndex => [DatabaseObjectKind.Index],
        ContainerActionKind.EmptyContainer => [DatabaseObjectKind.Catalog, DatabaseObjectKind.Table, DatabaseObjectKind.Collection],
        _ => [DatabaseObjectKind.Table, DatabaseObjectKind.Collection],
    };

    /// <summary>
    /// Whether the action removes data or structure. A change of a container counts: it may drop a column (Cassandra) or turn on
    /// the expiry that deletes items (DynamoDB).
    /// </summary>
    public static bool IsDestructive(ContainerActionKind kind) => kind
        is ContainerActionKind.DropDatabase or ContainerActionKind.DropContainer
        or ContainerActionKind.EmptyContainer or ContainerActionKind.DropIndex or ContainerActionKind.DropSchema or ContainerActionKind.AlterContainer;

    /// <summary>The operation name of the audit trail.</summary>
    public static string OperationOf(ContainerActionKind kind) => kind switch
    {
        ContainerActionKind.CreateDatabase => "data.database_create",
        ContainerActionKind.DropDatabase => "data.database_drop",
        ContainerActionKind.CreateContainer => "data.collection_create",
        ContainerActionKind.DropContainer => "data.collection_drop",
        ContainerActionKind.RenameContainer => "data.collection_rename",
        ContainerActionKind.EmptyContainer => "data.collection_empty",
        ContainerActionKind.CreateIndex => "data.index_create",
        ContainerActionKind.DropIndex => "data.index_drop",
        ContainerActionKind.CreateView => "data.view_create",
        ContainerActionKind.EditView => "data.view_edit",
        ContainerActionKind.CreateSchema => "data.schema_create",
        ContainerActionKind.DropSchema => "data.schema_drop",
        ContainerActionKind.AlterContainer => "data.collection_alter",
        _ => "data.validator_edit",
    };
}
