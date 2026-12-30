using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Contracts.Admin;

/// <summary>The closed set of administrative actions (ADR-MDA-020).</summary>
public enum AdminActionKind
{
    /// <summary>Creates a table in a schema or database.</summary>
    CreateTable,

    /// <summary>Renames a table.</summary>
    RenameTable,

    /// <summary>Removes every row of a table.</summary>
    TruncateTable,

    /// <summary>Drops a table.</summary>
    DropTable,

    /// <summary>Creates an index on a table.</summary>
    CreateIndex,

    /// <summary>Drops an index of a table.</summary>
    DropIndex,

    /// <summary>Reclaims space or refreshes statistics of one table.</summary>
    VacuumTable,

    /// <summary>Reclaims space or refreshes statistics of the whole database; it has no target object.</summary>
    VacuumDatabase,

    /// <summary>Creates a schema; it has no target object (ADR-MDA-093).</summary>
    CreateSchema,

    /// <summary>Drops an empty schema.</summary>
    DropSchema,

    /// <summary>Drops a view or a materialized view.</summary>
    DropView,

    /// <summary>Drops a routine, trigger, sequence, type or synonym, by the kind of the target (ADR-MDA-093).</summary>
    DropObject,

    /// <summary>Reads the query of a materialized view again.</summary>
    RefreshMaterializedView,

    /// <summary>Creates a sequence in a schema (ADR-MDA-093).</summary>
    CreateSequence,

    /// <summary>Changes a sequence; only the fields given are changed.</summary>
    AlterSequence,
}

/// <summary>The settings of a sequence a database accepts.</summary>
[Flags]
public enum SequenceOptions
{
    /// <summary>No sequences are created or altered.</summary>
    None = 0,

    /// <summary>The first value of a new sequence.</summary>
    Start = 1,

    /// <summary>The increment.</summary>
    Increment = 2,

    /// <summary>Lowest and highest values.</summary>
    Bounds = 4,

    /// <summary>Whether it starts again after the last value.</summary>
    Cycle = 8,

    /// <summary>How many values the server keeps ready.</summary>
    Cache = 16,

    /// <summary>The next value of an existing sequence can be set.</summary>
    Restart = 32,

    /// <summary>An existing sequence can be altered.</summary>
    Alter = 64,
}

/// <summary>
/// The settings of a sequence. In an alteration, <c>null</c> keeps what is there; in a creation, it leaves the default of
/// the database. All are whole numbers (an Oracle maximum does not fit 64 bits).
/// </summary>
/// <param name="Start">First value of a new sequence.</param>
/// <param name="Increment">Step between values; never zero.</param>
/// <param name="Minimum">Lowest value.</param>
/// <param name="Maximum">Highest value.</param>
/// <param name="Cycle">Whether it starts again after the last value.</param>
/// <param name="Cache">Values kept ready; 0 or 1 turns the cache off.</param>
/// <param name="Restart">Next value of an existing sequence.</param>
public sealed record SequenceSpec(
    decimal? Start = null,
    decimal? Increment = null,
    decimal? Minimum = null,
    decimal? Maximum = null,
    bool? Cycle = null,
    long? Cache = null,
    decimal? Restart = null);

/// <summary>Portable column types of "create table"; each dialect maps them to its own type.</summary>
public enum AdminColumnType
{
    /// <summary>32-bit integer.</summary>
    Integer,

    /// <summary>64-bit integer.</summary>
    BigInteger,

    /// <summary>Exact decimal (precision and scale).</summary>
    Decimal,

    /// <summary>Double-precision floating point.</summary>
    Double,

    /// <summary>Text (optional maximum length).</summary>
    Text,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>Date.</summary>
    Date,

    /// <summary>Date and time without a zone.</summary>
    DateTime,

    /// <summary>Date and time with a zone offset.</summary>
    DateTimeOffset,

    /// <summary>Unique identifier.</summary>
    Guid,

    /// <summary>Binary data.</summary>
    Binary,
}

/// <summary>One column of a new table.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Type">Portable type.</param>
/// <param name="Length">Maximum length of a text, or <c>null</c> for unlimited.</param>
/// <param name="Precision">Digits of a decimal (default 18).</param>
/// <param name="Scale">Decimals of a decimal (default 2).</param>
/// <param name="Nullable">Whether it accepts NULL (a primary key column never does).</param>
/// <param name="PrimaryKey">Whether it is part of the primary key.</param>
public sealed record AdminColumnSpec(
    string Name,
    AdminColumnType Type,
    int? Length = null,
    int? Precision = null,
    int? Scale = null,
    bool Nullable = true,
    bool PrimaryKey = false);

/// <summary>
/// An administrative action. There is no script in it: the application generates the script from these fields, both for
/// the preview and for the execution, so what the user confirmed is what runs.
/// </summary>
/// <param name="SessionId">Open session.</param>
/// <param name="Kind">Action.</param>
/// <param name="TargetObjectId">Schema or database (create table), table (the other table actions, create and drop index).</param>
/// <param name="Name">New table name, new name (rename), index name (create and drop index).</param>
/// <param name="Columns">Columns of the new table.</param>
/// <param name="IndexColumns">Columns of the new index.</param>
/// <param name="Unique">Whether the new index is unique.</param>
/// <param name="ConfirmationToken">Token of the preview the user confirmed.</param>
public sealed record AdminActionRequest(
    Guid SessionId,
    AdminActionKind Kind,
    string TargetObjectId,
    string? Name = null,
    IReadOnlyList<AdminColumnSpec>? Columns = null,
    IReadOnlyList<string>? IndexColumns = null,
    bool Unique = false,
    string? ConfirmationToken = null)
{
    /// <summary>Settings of a sequence to create or alter.</summary>
    public SequenceSpec? Sequence { get; init; }
}

/// <summary>The script of an action (always one statement of plain text, no parameters).</summary>
/// <param name="Text">The statement.</param>
/// <param name="Destructive">Whether it destroys data or structure.</param>
/// <param name="Target">Readable target, for example <c>main.items</c>.</param>
/// <param name="Notes">Codes of the warnings the dialect needs to show (see the interface strings).</param>
public sealed record AdminScript(string Text, bool Destructive, string Target, IReadOnlyList<string> Notes);

/// <summary>What the user sees before confirming (RF-MDA-014, CA-MDA-007).</summary>
/// <param name="Script">The exact statement that will run.</param>
/// <param name="Target">Readable target.</param>
/// <param name="Destructive">Whether it destroys data or structure.</param>
/// <param name="Production">Whether the connection is production.</param>
/// <param name="Blocked">Whether the connection is read-only: the action cannot run.</param>
/// <param name="Notes">Warning codes.</param>
/// <param name="Confirmation">Token to send back to run it; absent when blocked.</param>
public sealed record AdminPreviewDto(
    string Script,
    string Target,
    bool Destructive,
    bool Production,
    bool Blocked,
    IReadOnlyList<string> Notes,
    ConfirmationRequestDto? Confirmation);

/// <summary>Outcome of an action.</summary>
/// <param name="Applied">Whether it ran.</param>
/// <param name="ErrorCode">Error code, when not.</param>
/// <param name="Message">Error message, when not.</param>
/// <param name="ErrorKind">Why it failed, for the message the user sees: <c>permission</c>, <c>dependency</c>, <c>exists</c>, <c>not_found</c>, <c>unsupported</c> or <c>other</c>.</param>
/// <param name="Confirmation">Set when nothing ran because the user must confirm first.</param>
public sealed record AdminResultDto(bool Applied, string? ErrorCode, string? Message, string? ErrorKind, ConfirmationRequestDto? Confirmation);

/// <summary>Why an action failed, for the message the user sees (RF-MDA-015).</summary>
public static class AdminErrorKind
{
    /// <summary>The kind of <paramref name="error"/>, as in <see cref="AdminResultDto.ErrorKind"/>.</summary>
    public static string Of(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Category switch
        {
            ErrorCategory.Authorization => "permission",
            ErrorCategory.Dependency or ErrorCategory.Constraint => "dependency",
            ErrorCategory.Conflict => "exists",
            ErrorCategory.NotFound => "not_found",
            ErrorCategory.UnsupportedCapability => "unsupported",
            _ => "other",
        };
    }
}
