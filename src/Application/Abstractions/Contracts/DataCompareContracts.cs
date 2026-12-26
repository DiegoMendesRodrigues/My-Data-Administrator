using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Application.Contracts.Comparison;

/// <summary>Finest part of a date and time that is compared.</summary>
public enum DatePrecision
{
    /// <summary>Only the day.</summary>
    Days,

    /// <summary>Whole seconds.</summary>
    Seconds,

    /// <summary>Milliseconds.</summary>
    Milliseconds,

    /// <summary>Microseconds, or what the columns can hold when less.</summary>
    Microseconds,
}

/// <summary>What the user chooses to treat as equal (ADR-MDA-076). Keys are always compared exactly.</summary>
/// <param name="TrimTrailingSpaces">Ignores spaces at the end of texts.</param>
/// <param name="EmptyIsNull">An empty text equals NULL (always so when a side is Oracle).</param>
/// <param name="DatePrecision">Finest part of a date and time compared.</param>
/// <param name="NumericDecimals">Numbers are rounded to these decimal places; <c>null</c> compares them as they are.</param>
public sealed record DataCompareOptions(
    bool TrimTrailingSpaces = false,
    bool EmptyIsNull = false,
    DatePrecision DatePrecision = DatePrecision.Microseconds,
    int? NumericDecimals = null);

/// <summary>A comparison of the rows of two tables (RF-MDA-045).</summary>
/// <param name="SourceSessionId">Session read as the source.</param>
/// <param name="SourceObjectId">Source table.</param>
/// <param name="TargetSessionId">Session of the target; may be the source's, for two tables of one database.</param>
/// <param name="TargetObjectId">Target table.</param>
/// <param name="Mapping">Columns compared; <c>null</c> pairs those with the same name. The key columns must be among them.</param>
/// <param name="Options">What counts as equal.</param>
/// <param name="KeyColumns">Target columns that identify the rows, one of the declared unique keys; <c>null</c> is the row key.</param>
public sealed record DataCompareRequest(
    Guid SourceSessionId,
    string SourceObjectId,
    Guid TargetSessionId,
    string TargetObjectId,
    IReadOnlyList<TransferColumnMapping>? Mapping = null,
    DataCompareOptions? Options = null,
    IReadOnlyList<string>? KeyColumns = null);

/// <summary>A pair of columns.</summary>
/// <param name="Source">Column of the source.</param>
/// <param name="Target">Column of the target.</param>
/// <param name="IsKey">Whether it identifies the row.</param>
/// <param name="IsComparable">False when the types have no safe equivalence: the column is left out, never taken as equal.</param>
/// <param name="SourceType">Type in the source.</param>
/// <param name="TargetType">Type in the target.</param>
public sealed record ComparedColumn(string Source, string Target, bool IsKey, bool IsComparable, string? SourceType, string? TargetType);

/// <summary>The columns of the two tables, before comparing.</summary>
/// <param name="Columns">Pairs by name, with what identifies the row.</param>
/// <param name="SourceColumns">All the columns of the source.</param>
/// <param name="TargetColumns">All the columns of the target.</param>
/// <param name="Problem">Why these tables cannot be compared (no key on both sides); <c>null</c> when they can.</param>
public sealed record DataCompareColumnsDto(
    IReadOnlyList<ComparedColumn> Columns,
    IReadOnlyList<string> SourceColumns,
    IReadOnlyList<string> TargetColumns,
    string? Problem)
{
    /// <summary>
    /// The keys that may identify the rows, as target column names: the row key and the other unique keys without NULLs that
    /// the two tables declare. Filled only when the columns are described.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> KeyChoices { get; init; } = [];
}

/// <summary>Kind of difference.</summary>
public enum DataDifferenceKind
{
    /// <summary>In both, with other values.</summary>
    Different,

    /// <summary>Only in the source.</summary>
    OnlySource,

    /// <summary>Only in the target.</summary>
    OnlyTarget,
}

/// <summary>One row that differs: its key on each side and the hashes of what was compared. No other value is kept.</summary>
/// <param name="Kind">Kind of difference.</param>
/// <param name="KeyHash">Hash of the normalized key.</param>
/// <param name="SourceHash">Hash of the compared values in the source.</param>
/// <param name="TargetHash">Hash of the compared values in the target.</param>
/// <param name="SourceKey">Key as read from the source; <c>null</c> when only in the target.</param>
/// <param name="TargetKey">Key as read from the target; <c>null</c> when only in the source.</param>
public sealed record DataDifference(
    DataDifferenceKind Kind,
    UInt128 KeyHash,
    UInt128 SourceHash,
    UInt128 TargetHash,
    IReadOnlyList<object?>? SourceKey,
    IReadOnlyList<object?>? TargetKey);

/// <summary>What a comparison found.</summary>
/// <param name="Request">The request, with the mapping really compared.</param>
/// <param name="Columns">Columns compared, and those left out as not comparable.</param>
/// <param name="Same">Rows equal.</param>
/// <param name="Different">Rows with other values.</param>
/// <param name="OnlySource">Rows only in the source.</param>
/// <param name="OnlyTarget">Rows only in the target.</param>
/// <param name="Differences">The rows that differ, at most <see cref="DataCompareLimits.MaxKept"/> of each kind.</param>
/// <param name="Snapshot">Whether both sides were read from a snapshot; otherwise changes made meanwhile may show as differences.</param>
public sealed record DataComparisonDto(
    DataCompareRequest Request,
    IReadOnlyList<ComparedColumn> Columns,
    long Same,
    long Different,
    long OnlySource,
    long OnlyTarget,
    IReadOnlyList<DataDifference> Differences,
    bool Snapshot);

/// <summary>Limits of the comparison (ADR-MDA-076).</summary>
public static class DataCompareLimits
{
    /// <summary>Most rows of a table that are compared.</summary>
    public const long MaxRows = 5_000_000;

    /// <summary>Most differences the screen shows.</summary>
    public const int MaxShown = 10_000;

    /// <summary>Most differences of one kind kept to synchronize.</summary>
    public const int MaxKept = 100_000;

    /// <summary>Most changes of one synchronization.</summary>
    public const int MaxChanges = 100_000;
}

/// <summary>A difference with its cells, for the screen.</summary>
/// <param name="Difference">The difference.</param>
/// <param name="Source">Cells of the source, one per compared column; <c>null</c> when the row is not there.</param>
/// <param name="Target">Cells of the target.</param>
/// <param name="Changed">Which compared columns differ.</param>
public sealed record DifferenceRowDto(
    DataDifference Difference,
    IReadOnlyList<string?>? Source,
    IReadOnlyList<string?>? Target,
    IReadOnlyList<bool> Changed);

/// <summary>Takes differences to the target, in one direction only.</summary>
/// <param name="Comparison">What was compared.</param>
/// <param name="Insert">Inserts the rows only in the source.</param>
/// <param name="Update">Updates the different rows.</param>
/// <param name="Delete">Deletes the rows only in the target; off unless the user asks.</param>
/// <param name="ConfirmationToken">The confirmation the user gave; <c>null</c> asks for one.</param>
public sealed record SyncDataRequest(
    DataComparisonDto Comparison,
    bool Insert,
    bool Update,
    bool Delete = false,
    string? ConfirmationToken = null);

/// <summary>How a synchronization ended.</summary>
public enum SyncDataStatus
{
    /// <summary>Waiting for the user; nothing was written.</summary>
    ConfirmationRequired,

    /// <summary>All the changes are in the target.</summary>
    Applied,

    /// <summary>A row changed since the comparison: nothing was kept.</summary>
    Conflict,

    /// <summary>The database refused a change: nothing was kept.</summary>
    Failed,

    /// <summary>The answer of the commit was lost: nobody knows whether the changes stayed.</summary>
    CommitUnknown,
}

/// <summary>The result of a synchronization.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="Inserts">Rows to insert, or inserted.</param>
/// <param name="Updates">Rows to update, or updated.</param>
/// <param name="Deletes">Rows to delete, or deleted.</param>
/// <param name="ReferencingKeys">Foreign keys that point at the target table (deletes may cascade).</param>
/// <param name="Message">Why it failed.</param>
/// <param name="Confirmation">What the user has to confirm.</param>
public sealed record SyncDataResultDto(
    SyncDataStatus Status,
    int Inserts,
    int Updates,
    int Deletes,
    IReadOnlyList<string> ReferencingKeys,
    string? Message = null,
    ConfirmationRequestDto? Confirmation = null);
