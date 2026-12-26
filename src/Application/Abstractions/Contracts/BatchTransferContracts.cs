using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Contracts.Transfer;

/// <summary>What happens to one table of a batch transfer (RF-MDA-044, ADR-MDA-073).</summary>
public enum BatchTableAction
{
    /// <summary>Create the table in the target and copy its rows.</summary>
    Create,

    /// <summary>Copy the rows into an empty table of the target, whose structure is not changed.</summary>
    UseExisting,

    /// <summary>Leave the table out, even when another table refers to it.</summary>
    Ignore,

    /// <summary>The table was transferred by an earlier run: foreign keys find it under its target name.</summary>
    AlreadyTransferred,
}

/// <summary>A rule that is not recreated because the rows of the source would break it.</summary>
public enum BatchRuleKind
{
    /// <summary>A primary key, unique constraint or unique index.</summary>
    Key,

    /// <summary>A foreign key.</summary>
    ForeignKey,
}

/// <summary>A rule the user accepted to leave out, after a unit failed because of it.</summary>
/// <param name="Schema">Schema of the source table.</param>
/// <param name="Table">Source table.</param>
/// <param name="Kind">Kind of rule.</param>
/// <param name="Columns">Source columns of the rule.</param>
/// <param name="Count">Rows, or groups of rows, that break it.</param>
public sealed record BatchDroppedRule(string? Schema, string Table, BatchRuleKind Kind, IReadOnlyList<string> Columns, long Count = 0);

/// <summary>A table the user picked, or left out.</summary>
/// <param name="Schema">Schema of the source table; null when the dialect has none.</param>
/// <param name="Name">Name of the source table.</param>
/// <param name="Action">What to do; null takes the proposal.</param>
/// <param name="TargetName">Name in the target; null keeps the source name, or a free one.</param>
/// <param name="ExcludedColumns">Source columns that are not transferred.</param>
public sealed record BatchTableChoice(
    string? Schema,
    string Name,
    BatchTableAction? Action = null,
    string? TargetName = null,
    IReadOnlyList<string>? ExcludedColumns = null);

/// <summary>Creates and fills several tables of one open session in another one (ADR-MDA-073).</summary>
/// <param name="SourceSessionId">Session that reads.</param>
/// <param name="TargetSessionId">Session that writes.</param>
/// <param name="Tables">Tables picked; referenced tables may be added.</param>
/// <param name="TargetSchema">Schema of the target for every table; null takes the default.</param>
/// <param name="ConfirmationToken">Token of the analysis, tied to the whole plan.</param>
/// <param name="DroppedRules">Rules the user accepted to leave out.</param>
public sealed record BatchTransferRequest(
    Guid SourceSessionId,
    Guid TargetSessionId,
    IReadOnlyList<BatchTableChoice> Tables,
    string? TargetSchema = null,
    string? ConfirmationToken = null,
    IReadOnlyList<BatchDroppedRule>? DroppedRules = null);

/// <summary>How a rule of the source reaches the target.</summary>
public enum SolutionState
{
    /// <summary>Written another way; the item says what changes.</summary>
    Adapted,

    /// <summary>The table goes with all its rows, without this rule.</summary>
    NoEquivalent,

    /// <summary>A column that cannot be read: the table stays unchecked until the column is excluded.</summary>
    ColumnNotCopied,
}

/// <summary>One decision of the plan of solutions. Never holds a value of a row.</summary>
/// <param name="Table">Target table (<c>schema.name</c>).</param>
/// <param name="Code">Stable code (<c>fk.no_action</c>, <c>check.no_equivalent</c>...).</param>
/// <param name="State">How the rule arrives.</param>
/// <param name="Object">Column, key, index or constraint concerned.</param>
/// <param name="Message">Text for the user.</param>
/// <param name="Definition">Original definition of a rule that is not recreated.</param>
/// <param name="Number">Rows or size the decision is about.</param>
public sealed record SolutionItem(string Table, string Code, SolutionState State, string Object, string Message, string? Definition = null, long? Number = null);

/// <summary>A question about the rows of the source that the analysis needs answered. Only counts come back.</summary>
public enum SchemaProbeKind
{
    /// <summary>Rows whose foreign key points at no row.</summary>
    OrphanRows,

    /// <summary>Groups of rows with the same key values, comparing the given text columns as the case-insensitive target would.</summary>
    DuplicateKeys,

    /// <summary>Length, in the units of the target, of the longest text of one column.</summary>
    MaxTextLength,
}

/// <summary>A probe of the source.</summary>
/// <param name="Kind">Question.</param>
/// <param name="Table">Table asked about.</param>
/// <param name="Columns">Columns.</param>
/// <param name="ReferencedSchema">Schema of the referenced table (orphans).</param>
/// <param name="ReferencedTable">Referenced table (orphans).</param>
/// <param name="ReferencedColumns">Referenced columns (orphans).</param>
/// <param name="TextColumns">Columns whose trailing spaces are ignored, as SQL Server does (duplicates).</param>
/// <param name="IgnoreCase">Whether the same columns are compared without case (duplicates).</param>
public sealed record SchemaProbe(
    SchemaProbeKind Kind,
    SchemaTable Table,
    IReadOnlyList<string> Columns,
    string? ReferencedSchema = null,
    string? ReferencedTable = null,
    IReadOnlyList<string>? ReferencedColumns = null,
    IReadOnlyList<string>? TextColumns = null,
    bool IgnoreCase = false);

/// <summary>What the planner reads.</summary>
/// <param name="Source">Structure of the source.</param>
/// <param name="Target">Structure of the target.</param>
/// <param name="Request">Choices of the user.</param>
/// <param name="TargetRows">Rows of the target tables that may be reused, by <c>schema.name</c>.</param>
/// <param name="SameDatabase">Whether both sessions are the same database.</param>
public sealed record BatchPlanInput(
    SchemaSnapshot Source,
    SchemaSnapshot Target,
    BatchTransferRequest Request,
    IReadOnlyDictionary<string, long> TargetRows,
    bool SameDatabase);

/// <summary>A table of the plan.</summary>
/// <param name="Source">Table of the source.</param>
/// <param name="Target">Table as it is, or will be, in the target.</param>
/// <param name="Action">Create or use the existing one.</param>
/// <param name="Columns">Source column names copied, with the same names in the target.</param>
/// <param name="Create">Statements that create the table, without its indexes; null for an existing table.</param>
/// <param name="Indexes">Indexes created after the rows.</param>
/// <param name="ForeignKeys">Foreign keys added after the rows.</param>
/// <param name="DependsOn">Target tables of the batch that must be complete first.</param>
/// <param name="IncludedBy">Table whose foreign key brought this one into the batch; null when the user picked it.</param>
/// <param name="Blocked">Why the table is not transferred; null when it is.</param>
public sealed record BatchPlannedTable(
    SchemaTable Source,
    SchemaTable Target,
    BatchTableAction Action,
    IReadOnlyList<string> Columns,
    CreateTableChange? Create,
    IReadOnlyList<CreateIndexChange> Indexes,
    IReadOnlyList<AddForeignKeyChange> ForeignKeys,
    IReadOnlyList<string> DependsOn,
    string? IncludedBy,
    string? Blocked)
{
    /// <summary>Target table as <c>schema.name</c>.</summary>
    public string Key => Target.Schema is null ? Target.Name : Target.Schema + "." + Target.Name;
}

/// <summary>The plan of a batch.</summary>
/// <param name="Units">Tables that are transferred together (one, or a cycle of foreign keys), referenced first.</param>
/// <param name="Blocked">Tables left out, with the reason.</param>
/// <param name="Solutions">Decisions taken for keys, indexes, checks, types and columns.</param>
public sealed record BatchPlan(
    IReadOnlyList<IReadOnlyList<BatchPlannedTable>> Units,
    IReadOnlyList<BatchPlannedTable> Blocked,
    IReadOnlyList<SolutionItem> Solutions);

/// <summary>One table of the analysis, as the confirmation shows it.</summary>
/// <param name="Table">Planned table.</param>
/// <param name="SourceRows">Rows in the source.</param>
/// <param name="Statements">DDL of the table, in the order it runs; empty for an existing table.</param>
public sealed record BatchTableAnalysisDto(BatchPlannedTable Table, long SourceRows, IReadOnlyList<SchemaScriptStatement> Statements);

/// <summary>How a unit ended.</summary>
public enum BatchUnitStatus
{
    /// <summary>Rows, keys, indexes and foreign keys are in the target.</summary>
    Completed,

    /// <summary>Failed and undone.</summary>
    Failed,

    /// <summary>Not transferred, because a table it needs was not.</summary>
    NotStarted,

    /// <summary>The answer of a command was lost: only the server knows.</summary>
    Unknown,

    /// <summary>Failed, and a table created by this run could not be dropped: it has to be checked.</summary>
    Incomplete,
}

/// <summary>Result of a unit.</summary>
/// <param name="Tables">Target tables.</param>
/// <param name="Status">How it ended.</param>
/// <param name="RowsCopied">Rows kept in the target.</param>
/// <param name="ErrorCode">Why it failed.</param>
/// <param name="Message">Message of the failure.</param>
/// <param name="DependsOn">Table that was not transferred and that this one needs.</param>
/// <param name="Suggestions">Rules the rows break: without them the unit can go.</param>
/// <param name="UsedFallback">Whether the unit only went with the confirmed second plan.</param>
public sealed record BatchUnitReport(
    IReadOnlyList<string> Tables,
    BatchUnitStatus Status,
    long RowsCopied,
    string? ErrorCode = null,
    string? Message = null,
    string? DependsOn = null,
    IReadOnlyList<BatchDroppedRule>? Suggestions = null,
    bool UsedFallback = false);

/// <summary>What a batch would do, or did.</summary>
/// <param name="Applied">Whether every unit completed.</param>
/// <param name="Tables">Tables of the plan, in order.</param>
/// <param name="Blocked">Tables left out.</param>
/// <param name="Solutions">Plan of solutions.</param>
/// <param name="SnapshotSource">Whether the source is read in one consistent snapshot.</param>
/// <param name="Units">Results; empty while only analysing.</param>
/// <param name="Confirmation">Set when the user has to confirm.</param>
/// <param name="DroppedOnFailure">Tables created by this run that are dropped if their unit fails (targets without transactional DDL).</param>
/// <param name="Fallbacks">Foreign keys that are recreated for new rows only, when rows without a parent are found while running.</param>
public sealed record BatchTransferReportDto(
    bool Applied,
    IReadOnlyList<BatchTableAnalysisDto> Tables,
    IReadOnlyList<BatchPlannedTable> Blocked,
    IReadOnlyList<SolutionItem> Solutions,
    bool SnapshotSource,
    IReadOnlyList<BatchUnitReport> Units,
    ConfirmationRequestDto? Confirmation,
    IReadOnlyList<string>? DroppedOnFailure = null,
    IReadOnlyList<string>? Fallbacks = null);

/// <summary>A unit that may have left tables behind.</summary>
/// <param name="Id">Record.</param>
/// <param name="Connection">Name of the connection.</param>
/// <param name="Database">Database, when the connection has several.</param>
/// <param name="Tables">Tables to check.</param>
/// <param name="CreatedAtUtc">When the unit started.</param>
public sealed record TransferLeftoverDto(Guid Id, string Connection, string? Database, IReadOnlyList<string> Tables, DateTimeOffset CreatedAtUtc);

/// <summary>Format of an operation report.</summary>
public enum OperationReportFormat
{
    /// <summary>Plain text, tab separated.</summary>
    Txt,

    /// <summary>CSV.</summary>
    Csv,

    /// <summary>Spreadsheet.</summary>
    Xlsx,
}

/// <summary>A report to save. Texts are ready to show; they never hold values of rows.</summary>
/// <param name="Path">Destination file.</param>
/// <param name="Format">Format.</param>
/// <param name="Summary">Lines before the table (text format only).</param>
/// <param name="Header">Column names.</param>
/// <param name="Rows">Rows.</param>
public sealed record OperationReportRequest(
    string Path, OperationReportFormat Format, IReadOnlyList<string> Summary, IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows);
