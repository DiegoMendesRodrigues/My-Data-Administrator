using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Editing;

/// <summary>What a change does to a row.</summary>
public enum RowChangeKind
{
    /// <summary>Changes cells of an existing row.</summary>
    Update,

    /// <summary>Adds a row.</summary>
    Insert,

    /// <summary>Removes a row.</summary>
    Delete,
}

/// <summary>A cell value as the user typed it; the use case converts it to the type of the column.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Text">Text of the value; <c>null</c> is SQL NULL and an empty string is an empty text.</param>
public sealed record CellEditDto(string Column, string? Text)
{
    /// <summary>A binary value read from a file (ADR-MDA-094); <see cref="Text"/> is then null.</summary>
    public byte[]? Bytes { get; init; }
}

/// <summary>Limits of the editing of rows.</summary>
public static class EditLimits
{
    /// <summary>Largest large object read on demand or written, in bytes (ADR-MDA-094).</summary>
    public const int MaxLobBytes = 16 * 1024 * 1024;
}

/// <summary>One change to one row.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Key">Original primary key values (typed, as read from the page) of the row to update or delete.</param>
/// <param name="Values">Cells to set (update) or to insert; empty for a delete.</param>
public sealed record RowChangeDto(RowChangeKind Kind, IReadOnlyList<object?>? Key, IReadOnlyList<CellEditDto> Values)
{
    /// <summary>
    /// Values the changed columns had when the row was read (ADR-MDA-094). The update is refused when another writer
    /// changed one of them since.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Originals { get; init; }
}

/// <summary>Request to apply the pending changes of one table in one go (RF-MDA-031, ADR-MDA-018).</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Table to change.</param>
/// <param name="Changes">Changes, applied in order.</param>
/// <param name="ConfirmationToken">Token of a confirmation the user already gave for this exact set.</param>
public sealed record ApplyDataChangesRequest(
    Guid SessionId,
    string ObjectId,
    IReadOnlyList<RowChangeDto> Changes,
    string? ConfirmationToken = null);

/// <summary>Outcome of applying changes.</summary>
/// <param name="Applied">Whether every change was applied.</param>
/// <param name="ChangesApplied">Changes that stay in the database (all of them, or none when it was undone).</param>
/// <param name="TransactionUsed">Whether the changes ran in a transaction; without one, applied changes cannot be undone.</param>
/// <param name="ErrorCode">Error code, when not applied.</param>
/// <param name="ErrorMessage">Error message, when not applied.</param>
/// <param name="FailedChangeIndex">Index of the change that failed, when known.</param>
/// <param name="Confirmation">Set when nothing ran because the Security Engine wants a confirmation first.</param>
public sealed record DataChangesResultDto(
    bool Applied,
    int ChangesApplied,
    bool TransactionUsed,
    string? ErrorCode,
    string? ErrorMessage,
    int? FailedChangeIndex,
    ConfirmationRequestDto? Confirmation);
