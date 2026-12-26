namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Kind of object the search in a whole database finds (RF-MDA-016).</summary>
public enum FoundObjectKind
{
    /// <summary>Table or collection.</summary>
    Table,

    /// <summary>Column or field.</summary>
    Column,

    /// <summary>View or materialized view.</summary>
    View,

    /// <summary>Procedure, function or package.</summary>
    Routine,

    /// <summary>Index.</summary>
    Index,

    /// <summary>Trigger.</summary>
    Trigger,
}

/// <summary>One object found.</summary>
/// <param name="Kind">Kind.</param>
/// <param name="Schema">Schema or database; <c>null</c> when the database has no schemas.</param>
/// <param name="Table">Table the object belongs to (columns, indexes, triggers), or <c>null</c>.</param>
/// <param name="Name">Name.</param>
/// <param name="InDefinition">Whether the term was found only in the text of the definition.</param>
public sealed record FoundObject(FoundObjectKind Kind, string? Schema, string? Table, string Name, bool InDefinition);

/// <summary>What to look for. The term is always a parameter of the command, never part of its text.</summary>
/// <param name="Term">Text the name must contain, ignoring case.</param>
/// <param name="Kinds">Kinds wanted.</param>
/// <param name="Definitions">Whether the text of views, routines and triggers is searched too.</param>
public sealed record ObjectSearchQuery(string Term, IReadOnlySet<FoundObjectKind> Kinds, bool Definitions);

/// <summary>
/// One read of the search. It is either a command of the catalog, whose result has the columns <c>schema, table, name,
/// in_definition</c> in this order, or a read the connector does itself (databases without SQL).
/// </summary>
/// <param name="Kind">The kind it finds, to say what could not be searched.</param>
/// <param name="Command">Catalog command, or <c>null</c>.</param>
/// <param name="Read">Read of the connector, or <c>null</c>.</param>
public sealed record ObjectSearchStep(
    FoundObjectKind Kind,
    DatabaseCommand? Command,
    Func<IDatabaseSession, CancellationToken, Task<BuildingBlocks.Result<IReadOnlyList<FoundObject>>>>? Read = null);

/// <summary>
/// Search of objects in the whole database of a session (RF-MDA-016, ADR-MDA-074). A connector without it returns <c>null</c>
/// from <see cref="IDatabaseConnector.ObjectSearch"/>.
/// </summary>
public interface IObjectSearchProvider
{
    /// <summary>The reads of a search; a kind the database does not have gives no step.</summary>
    IReadOnlyList<ObjectSearchStep> BuildSteps(ObjectSearchQuery query);

    /// <summary>
    /// A command of the catalog that returns <c>schema, table, rows</c> estimated by the server, or <c>null</c> when it keeps no
    /// estimate.
    /// </summary>
    DatabaseCommand? BuildRowEstimate() => null;
}
