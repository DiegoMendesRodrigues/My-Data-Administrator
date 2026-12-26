using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Generation;

/// <summary>Limits of the generator of fictitious data (RF-MDA-036, ADR-MDA-077).</summary>
public static class GenerationLimits
{
    /// <summary>Rows proposed for a table the user picks.</summary>
    public const int DefaultRows = 1_000;

    /// <summary>Most rows of one batch, all tables together.</summary>
    public const int MaxRows = 1_000_000;

    /// <summary>Above this, the screen warns about the size of the transaction.</summary>
    public const int LargeRows = 100_000;

    /// <summary>Rows of the preview, per table.</summary>
    public const int PreviewRows = 20;

    /// <summary>Most keys read from a referenced table.</summary>
    public const int MaxReferenceKeys = 10_000;

    /// <summary>Most existing combinations read to keep a unique key.</summary>
    public const int MaxExistingCombinations = 100_000;

    /// <summary>Dates are generated back from this moment, never from the clock, so that a seed repeats them.</summary>
    public static DateTime ReferenceDate { get; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
}

/// <summary>IDs of the value generators.</summary>
public static class GeneratorIds
{
    /// <summary>Full name.</summary>
    public const string Name = "name";

    /// <summary>First name.</summary>
    public const string FirstName = "firstName";

    /// <summary>Last name.</summary>
    public const string LastName = "lastName";

    /// <summary>E-mail at <c>example.com</c>.</summary>
    public const string Email = "email";

    /// <summary>Telephone.</summary>
    public const string Phone = "phone";

    /// <summary>CPF with wrong check digits.</summary>
    public const string Cpf = "cpf";

    /// <summary>CNPJ with wrong check digits.</summary>
    public const string Cnpj = "cnpj";

    /// <summary>Company name.</summary>
    public const string Company = "company";

    /// <summary>City.</summary>
    public const string City = "city";

    /// <summary>State abbreviation.</summary>
    public const string State = "state";

    /// <summary>Country.</summary>
    public const string Country = "country";

    /// <summary>Street address.</summary>
    public const string Address = "address";

    /// <summary>Postal code.</summary>
    public const string ZipCode = "zip";

    /// <summary>Some words.</summary>
    public const string Text = "text";

    /// <summary>One of the values given, separated by semicolons.</summary>
    public const string List = "list";

    /// <summary>1, 2, 3… after the largest value there.</summary>
    public const string Sequence = "sequence";

    /// <summary>UUID.</summary>
    public const string Uuid = "uuid";

    /// <summary>Whole number.</summary>
    public const string Integer = "integer";

    /// <summary>Number with decimals.</summary>
    public const string Decimal = "decimal";

    /// <summary>True or false.</summary>
    public const string Boolean = "boolean";

    /// <summary>Date.</summary>
    public const string Date = "date";

    /// <summary>Date and time.</summary>
    public const string DateTime = "datetime";

    /// <summary>Time of day.</summary>
    public const string Time = "time";

    /// <summary>Random bytes.</summary>
    public const string Binary = "binary";

    /// <summary>A small JSON object.</summary>
    public const string Json = "json";

    /// <summary>The column is left out of the INSERT.</summary>
    public const string Skip = "skip";
}

/// <summary>What the user chose for a column.</summary>
/// <param name="Column">Column name.</param>
/// <param name="GeneratorId">Generator; null takes the suggestion.</param>
/// <param name="NullPercent">Share of rows left NULL, 0 to 100; null is 0.</param>
/// <param name="Argument">Values of the list generator, separated by semicolons.</param>
public sealed record GenerationColumnChoice(string Column, string? GeneratorId = null, int? NullPercent = null, string? Argument = null);

/// <summary>What the user chose for a table.</summary>
/// <param name="Schema">Schema; null when the dialect has none.</param>
/// <param name="Name">Table.</param>
/// <param name="Chosen">Whether the user wants rows in it; false only carries settings for a table the application may include.</param>
/// <param name="Rows">Rows wanted; null takes the proposal.</param>
/// <param name="Excluded">The user took an included table out of the batch.</param>
/// <param name="Columns">Settings of columns.</param>
public sealed record GenerationTableChoice(
    string? Schema,
    string Name,
    bool Chosen = true,
    int? Rows = null,
    bool Excluded = false,
    IReadOnlyList<GenerationColumnChoice>? Columns = null);

/// <summary>Generates fictitious rows in tables of an open session.</summary>
/// <param name="SessionId">Session that writes.</param>
/// <param name="Tables">Tables and their settings.</param>
/// <param name="Seed">The same seed, choices and existing keys repeat the same rows.</param>
/// <param name="ConfirmationToken">Token of the question, tied to the whole plan.</param>
public sealed record GenerationRequest(
    Guid SessionId, IReadOnlyList<GenerationTableChoice> Tables, int Seed, string? ConfirmationToken = null);

/// <summary>A remark of the plan; the text is written by the screen from the code.</summary>
/// <param name="Code">Stable code.</param>
/// <param name="Detail">Column or table concerned.</param>
public sealed record GenerationNote(string Code, string? Detail = null);

/// <summary>A column of the plan.</summary>
/// <param name="Name">Column.</param>
/// <param name="Type">Native type.</param>
/// <param name="Generator">Generator in use; null when the database fills it (identity) or a foreign key does.</param>
/// <param name="Generators">Generators that fit the column.</param>
/// <param name="NullPercent">Share of NULL.</param>
/// <param name="Argument">List of values.</param>
/// <param name="Nullable">Whether NULL is accepted.</param>
/// <param name="IsIdentity">Whether the server gives the value.</param>
/// <param name="ReferencedTable">Table of the foreign key that fills the column.</param>
public sealed record GenerationColumnPlan(
    string Name,
    string Type,
    string? Generator,
    IReadOnlyList<string> Generators,
    int NullPercent,
    string? Argument,
    bool Nullable,
    bool IsIdentity,
    string? ReferencedTable);

/// <summary>A table of the plan.</summary>
/// <param name="Schema">Schema.</param>
/// <param name="Name">Table.</param>
/// <param name="Rows">Rows that will be written.</param>
/// <param name="Chosen">Whether the user picked it; otherwise the application included it.</param>
/// <param name="IncludedBy">Table whose foreign key brought it in.</param>
/// <param name="Group">Tables linked by foreign keys share a group, written in one transaction.</param>
/// <param name="Blocked">Why no row is written in it; null when it is written.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Notes">Warnings.</param>
public sealed record GenerationTablePlan(
    string? Schema,
    string Name,
    int Rows,
    bool Chosen,
    string? IncludedBy,
    int Group,
    GenerationNote? Blocked,
    IReadOnlyList<GenerationColumnPlan> Columns,
    IReadOnlyList<GenerationNote> Notes)
{
    /// <summary><c>schema.name</c>.</summary>
    public string Key => Schema is null ? Name : Schema + "." + Name;
}

/// <summary>One write of a group: some rows of one table.</summary>
/// <param name="Table">Table key.</param>
/// <param name="Rows">Rows of this write.</param>
/// <param name="EmptyReferences">Foreign keys (by their position in the table) left NULL in these rows.</param>
public sealed record GenerationStep(string Table, int Rows, IReadOnlyList<int> EmptyReferences);

/// <summary>The plan of a batch.</summary>
/// <param name="Tables">Tables in the order they are written, then the blocked ones.</param>
/// <param name="Steps">Writes, in order, of the tables that are not blocked.</param>
/// <param name="SelfFirst">Table keys whose first row refers to itself.</param>
public sealed record GenerationPlan(
    IReadOnlyList<GenerationTablePlan> Tables, IReadOnlyList<GenerationStep> Steps, IReadOnlyList<string> SelfFirst)
{
    /// <summary>Rows of all the tables that will be written.</summary>
    public long TotalRows => Tables.Where(t => t.Blocked is null).Sum(t => (long)t.Rows);
}

/// <summary>Twenty rows of one table, as they would be written. Nothing is written.</summary>
/// <param name="Table">Table key.</param>
/// <param name="Columns">Columns written.</param>
/// <param name="Rows">Texts; a key that does not exist yet reads "key of …".</param>
public sealed record GenerationPreviewTable(string Table, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows);

/// <summary>What the preview shows.</summary>
/// <param name="Plan">Plan.</param>
/// <param name="Previews">Rows of each table that will be written.</param>
public sealed record GenerationPreviewDto(GenerationPlan Plan, IReadOnlyList<GenerationPreviewTable> Previews);

/// <summary>How the writes of a table ended.</summary>
public enum GenerationStatus
{
    /// <summary>Rows are in the table.</summary>
    Completed,

    /// <summary>Failed; its group was undone when there is a transaction.</summary>
    Failed,

    /// <summary>Not written because something before it failed or was cancelled.</summary>
    NotStarted,

    /// <summary>The answer of the commit was lost: only the server knows.</summary>
    Unknown,
}

/// <summary>A change that may let a failed table go.</summary>
/// <param name="Column">Column concerned.</param>
/// <param name="Generator">Generator to use (<see cref="GeneratorIds.Skip"/> leaves the column out); null keeps it.</param>
/// <param name="NullPercent">Share of NULL to use; null keeps it.</param>
public sealed record GenerationSuggestion(string Column, string? Generator, int? NullPercent);

/// <summary>Result of one table.</summary>
/// <param name="Table">Table key.</param>
/// <param name="Rows">Rows kept in the table by this run.</param>
/// <param name="Status">How it ended.</param>
/// <param name="ErrorCode">Why it failed.</param>
/// <param name="Message">Message of the server, shown only on screen.</param>
/// <param name="KeyRange">First and last key written, when the application gave them in sequence.</param>
/// <param name="Suggestions">Ready solutions.</param>
public sealed record GenerationTableResult(
    string Table,
    long Rows,
    GenerationStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    string? KeyRange = null,
    IReadOnlyList<GenerationSuggestion>? Suggestions = null);

/// <summary>What a run would do, or did.</summary>
/// <param name="Plan">Plan of the run.</param>
/// <param name="Results">Empty while asking.</param>
/// <param name="Transactional">Whether a failure undoes the group.</param>
/// <param name="Confirmation">Set when the user has to confirm; nothing was written.</param>
/// <param name="Production">Whether the connection is a production one.</param>
public sealed record GenerationReportDto(
    GenerationPlan Plan,
    IReadOnlyList<GenerationTableResult> Results,
    bool Transactional,
    ConfirmationRequestDto? Confirmation,
    bool Production)
{
    /// <summary>Whether every table of the plan that could be written was.</summary>
    public bool Applied => Results.Count > 0 && Results.All(r => r.Status == GenerationStatus.Completed);
}
