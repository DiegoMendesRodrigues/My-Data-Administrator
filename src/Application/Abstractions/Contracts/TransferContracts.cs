using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Transfer;

/// <summary>One column of the source goes to one column of the target (RF-MDA-044).</summary>
/// <param name="SourceColumn">Column of the source table.</param>
/// <param name="TargetColumn">Column of the target table.</param>
public sealed record TransferColumnMapping(string SourceColumn, string TargetColumn);

/// <summary>A table of an open session, as the transfer lists it.</summary>
/// <param name="ObjectId">Object ID of the table in its connector.</param>
/// <param name="Schema">Schema or database, when the connector has one.</param>
/// <param name="Name">Table name.</param>
public sealed record TableRefDto(string ObjectId, string? Schema, string Name);

/// <summary>What to do when the target table already has rows (ADR-MDA-082).</summary>
public enum TransferExistingRows
{
    /// <summary>Copies only the rows whose key is not in the target yet; nothing of the target changes.</summary>
    SkipExisting,

    /// <summary>Deletes the rows of the target and copies everything, in one transaction.</summary>
    Replace,

    /// <summary>Copies every row, whatever the target has.</summary>
    AppendAll,
}

/// <summary>Copies the rows of a table of one open session into a table of another open session (RF-MDA-044, ADR-MDA-027).</summary>
/// <param name="SourceSessionId">Session that reads.</param>
/// <param name="SourceObjectId">Table to read.</param>
/// <param name="TargetSessionId">Session that writes; it must be another session than the source.</param>
/// <param name="TargetObjectId">Existing table to write.</param>
/// <param name="Mapping">Columns to copy; null maps the columns that have the same name, ignoring case.</param>
/// <param name="MaxRows">Most rows to copy; null copies every row.</param>
/// <param name="BatchRows">Most rows of each multi-row INSERT.</param>
/// <param name="ConfirmationToken">Token of the analysis, tied to the whole request.</param>
/// <param name="ExistingRows">What to do when the target already has rows.</param>
public sealed record TransferRequest(
    Guid SourceSessionId,
    string SourceObjectId,
    Guid TargetSessionId,
    string TargetObjectId,
    IReadOnlyList<TransferColumnMapping>? Mapping = null,
    long? MaxRows = null,
    int BatchRows = 1000,
    string? ConfirmationToken = null,
    TransferExistingRows ExistingRows = TransferExistingRows.SkipExisting);

/// <summary>What a transfer would do, found without writing anything.</summary>
/// <param name="Source">Name of the source table.</param>
/// <param name="Target">Name of the target table.</param>
/// <param name="SourceRows">Rows in the source table (a count, taken when analysing).</param>
/// <param name="Mapping">The columns that will be copied.</param>
/// <param name="UnmappedTargetColumns">Columns of the target that get no value (they take their default, or NULL).</param>
/// <param name="UnmappedSourceColumns">Columns of the source that are not copied.</param>
/// <param name="Transactional">Whether the writes run in one transaction.</param>
/// <param name="Production">Whether the target is a production connection.</param>
public sealed record TransferAnalysisDto(
    string Source,
    string Target,
    long SourceRows,
    IReadOnlyList<TransferColumnMapping> Mapping,
    IReadOnlyList<string> UnmappedTargetColumns,
    IReadOnlyList<string> UnmappedSourceColumns,
    bool Transactional,
    bool Production)
{
    /// <summary>Rows the target already has.</summary>
    public long TargetRows { get; init; }

    /// <summary>Columns that identify a row of the target, when all of them are copied and can be compared; otherwise empty.</summary>
    public IReadOnlyList<string> KeyColumns { get; init; } = [];

    /// <summary>What will happen to a target with rows; an empty target takes every row.</summary>
    public TransferExistingRows EffectiveMode { get; init; } = TransferExistingRows.AppendAll;
}

/// <summary>How a transfer went. It never has a value of any row.</summary>
/// <param name="Applied">Whether the rows are in the target.</param>
/// <param name="RowsRead">Rows read from the source.</param>
/// <param name="RowsInserted">Rows that stay in the target (0 after a rollback).</param>
/// <param name="Transactional">Whether the writes ran in one transaction.</param>
/// <param name="ErrorCode">Error code, when it did not apply.</param>
/// <param name="Message">Error message.</param>
/// <param name="FailedRow">1-based number of the first row of the batch that failed.</param>
/// <param name="ElapsedMilliseconds">Time taken.</param>
/// <param name="Analysis">The analysis the report is about.</param>
/// <param name="Confirmation">The confirmation to send back, when the run needs one.</param>
public sealed record TransferReportDto(
    bool Applied,
    long RowsRead,
    long RowsInserted,
    bool Transactional,
    string? ErrorCode,
    string? Message,
    long? FailedRow,
    long ElapsedMilliseconds,
    TransferAnalysisDto Analysis,
    ConfirmationRequestDto? Confirmation)
{
    /// <summary>Rows of the source left out because their key was already in the target.</summary>
    public long RowsSkipped { get; init; }

    /// <summary>MySQL zero dates (0000-00-00) written as NULL.</summary>
    public long ZeroDates { get; init; }

    /// <summary>Rows of the target deleted before the copy.</summary>
    public long RowsDeleted { get; init; }
}

/// <summary>Copies the rows of every table of one open session into the same tables of another (ADR-MDA-064).</summary>
/// <param name="SourceSessionId">Session that reads.</param>
/// <param name="TargetSessionId">Session that writes; its tables must exist and be empty.</param>
/// <param name="ConfirmationToken">Token of the preview; null only analyses.</param>
/// <param name="ReplaceTarget">Whether target tables with rows are emptied first, instead of being left as they are.</param>
public sealed record CopyDatabaseRequest(Guid SourceSessionId, Guid TargetSessionId, string? ConfirmationToken = null, bool ReplaceTarget = false);

/// <summary>One table of the copy of a database.</summary>
/// <param name="Table">Table name.</param>
/// <param name="SourceRows">Rows in the source.</param>
/// <param name="TargetRows">Rows the target had before the copy.</param>
/// <param name="RowsCopied">Rows kept in the target by the copy.</param>
/// <param name="Skipped">Whether it was left as it was because the target already had rows.</param>
public sealed record CopyTableSummary(string Table, long SourceRows, long TargetRows, long RowsCopied, bool Skipped);

/// <summary>What the copy of a database would do, or did.</summary>
/// <param name="Applied">Whether everything was copied and kept.</param>
/// <param name="Tables">Tables to copy.</param>
/// <param name="SourceRows">Rows in the source.</param>
/// <param name="RowsCopied">Rows kept in the target.</param>
/// <param name="ZeroDates">MySQL zero dates written as NULL.</param>
/// <param name="ErrorCode">Why it failed; null on success.</param>
/// <param name="Message">Message of the failure.</param>
/// <param name="FailedTable">Table that failed.</param>
/// <param name="Confirmation">Set when the user has to confirm.</param>
public sealed record CopyDatabaseReportDto(
    bool Applied,
    int Tables,
    long SourceRows,
    long RowsCopied,
    long ZeroDates,
    string? ErrorCode,
    string? Message,
    string? FailedTable,
    ConfirmationRequestDto? Confirmation)
{
    /// <summary>What happens, or happened, to each table.</summary>
    public IReadOnlyList<CopyTableSummary> Details { get; init; } = [];

    /// <summary>Tables left as they were because the target already had rows in them.</summary>
    public IReadOnlyList<string> SkippedTables => [.. Details.Where(d => d.Skipped).Select(d => d.Table)];
}
