using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Contracts.Search;

/// <summary>Limits of the search in a whole database (ADR-MDA-074).</summary>
public static class SearchLimits
{
    /// <summary>Longest term.</summary>
    public const int MaxTermLength = 500;

    /// <summary>Most objects shown.</summary>
    public const int MaxObjects = 1_000;

    /// <summary>Most findings per table.</summary>
    public const int MaxPerTable = 100;

    /// <summary>Most findings in all.</summary>
    public const int MaxTotal = 1_000;

    /// <summary>Seconds given to each table.</summary>
    public const int TableTimeoutSeconds = 30;

    /// <summary>Most columns searched in one table.</summary>
    public const int MaxColumns = 400;
}

/// <summary>Why something was not searched.</summary>
public enum NotSearchedReason
{
    /// <summary>The server refused or failed; <see cref="NotSearchedDto.Detail"/> says why.</summary>
    Failed,

    /// <summary>It took longer than the limit.</summary>
    Timeout,

    /// <summary>The limit of findings in all was reached before it.</summary>
    TotalLimit,

    /// <summary>More findings than the limit of one table: some are missing.</summary>
    Cut,

    /// <summary>The table has more columns than one search takes: some were left out.</summary>
    TooManyColumns,

    /// <summary>The search was cancelled before it.</summary>
    Cancelled,
}

/// <summary>Something that was not searched, or not wholly.</summary>
/// <param name="Name">Table or kind of object.</param>
/// <param name="Reason">Why.</param>
/// <param name="Detail">Message of the server, when there is one.</param>
public sealed record NotSearchedDto(string Name, NotSearchedReason Reason, string? Detail = null);

/// <summary>Request of a search of objects. The term stays in memory: never logged, audited or stored.</summary>
/// <param name="SessionId">The open session, whose database is searched.</param>
/// <param name="Term">Text the names contain.</param>
/// <param name="Kinds">Kinds wanted.</param>
/// <param name="Definitions">Whether definitions are searched too.</param>
public sealed record ObjectSearchRequest(Guid SessionId, string Term, IReadOnlySet<FoundObjectKind> Kinds, bool Definitions);

/// <summary>What a search of objects found.</summary>
/// <param name="Objects">Objects.</param>
/// <param name="NotSearched">Kinds that could not be searched, or were cut.</param>
/// <param name="Cancelled">Whether the user stopped it: what is here is partial.</param>
public sealed record ObjectSearchDto(IReadOnlyList<FoundObject> Objects, IReadOnlyList<NotSearchedDto> NotSearched, bool Cancelled)
{
    /// <summary>Whether everything was searched.</summary>
    public bool IsComplete => !Cancelled && NotSearched.Count == 0;
}

/// <summary>One table a search of data would read.</summary>
/// <param name="ObjectId">Object ID.</param>
/// <param name="Schema">Schema, when there is one.</param>
/// <param name="Name">Name.</param>
/// <param name="EstimatedRows">Rows the catalog of the server estimates, or <c>null</c> when it keeps none.</param>
public sealed record SearchTableDto(string ObjectId, string? Schema, string Name, long? EstimatedRows)
{
    /// <summary>Schema and name.</summary>
    public string Display => Schema is null ? Name : Schema + "." + Name;
}

/// <summary>What the search of data would read, shown before it starts (RN-MDA-009).</summary>
/// <param name="Tables">Tables.</param>
/// <param name="Environment">Environment of the connection, to warn about production.</param>
/// <param name="SampledFields">Whether fields are only those seen in a sample (document databases).</param>
public sealed record DataSearchPlanDto(IReadOnlyList<SearchTableDto> Tables, EnvironmentKind Environment, bool SampledFields)
{
    /// <summary>Most tables listed; a plan of this size may have been cut.</summary>
    public const int MaxTables = 5_000;
}

/// <summary>Request of a search of data. The term and what is found stay in memory.</summary>
/// <param name="SessionId">The open session, whose database is searched.</param>
/// <param name="Term">Text to look for.</param>
/// <param name="Tables">Tables to read, from the plan.</param>
/// <param name="Numbers">Whether number columns are searched as text.</param>
/// <param name="Dates">Whether date and time columns are searched as text.</param>
/// <param name="Identifiers">Whether UUID columns are searched as text.</param>
public sealed record DataSearchRequest(
    Guid SessionId,
    string Term,
    IReadOnlyList<SearchTableDto> Tables,
    bool Numbers = false,
    bool Dates = false,
    bool Identifiers = false);

/// <summary>One finding.</summary>
/// <param name="Table">Table.</param>
/// <param name="Column">Column that contains the term.</param>
/// <param name="Key">Values that identify the row, as <c>name=value</c>; empty when the table has no key.</param>
/// <param name="Snippet">Part of the value around the term.</param>
/// <param name="Matched">The term as the value writes it, which the filter of the grid (case-sensitive in some servers) finds.</param>
public sealed record DataFindingDto(SearchTableDto Table, string Column, string Key, string Snippet, string Matched);

/// <summary>What a search of data found.</summary>
/// <param name="Findings">Findings.</param>
/// <param name="NotSearched">Tables that could not be searched, or were cut.</param>
/// <param name="TablesSearched">Tables read.</param>
/// <param name="Cancelled">Whether the user stopped it.</param>
public sealed record DataSearchDto(
    IReadOnlyList<DataFindingDto> Findings, IReadOnlyList<NotSearchedDto> NotSearched, int TablesSearched, bool Cancelled)
{
    /// <summary>Whether everything was searched.</summary>
    public bool IsComplete => !Cancelled && NotSearched.Count == 0;
}
