namespace MyDataAdministrator.Application.Contracts.Queries;

/// <summary>Which part of the editor text is executed.</summary>
public enum QueryExecutionMode
{
    /// <summary>The selected text.</summary>
    SelectedText,

    /// <summary>The statement under the cursor.</summary>
    CurrentStatement,

    /// <summary>The whole script.</summary>
    Script,
}

/// <summary>Request to execute a command on an open session.</summary>
/// <param name="SessionId">Open session to run on.</param>
/// <param name="Sql">Command text.</param>
/// <param name="Mode">Which part of the editor text this is.</param>
/// <param name="CommandTimeoutSeconds">Command timeout, or the default.</param>
/// <param name="Parameters">Values of the <c>:name</c> parameters of the text, sent apart from it (ADR-MDA-067).</param>
/// <param name="ConfirmationToken">Token received with <c>query.confirmation_required</c>, when the user confirmed (ADR-MDA-015).</param>
/// <param name="MaxRows">Rows read per result set, up to the limit of the application; the limit when absent (ADR-MDA-057).</param>
/// <param name="RequireRead">Refuses the command unless it is classified as a read; used to run a shown result again (ADR-MDA-057).</param>
/// <param name="Variables">Text of each <c>${name}</c> of the script; the history keeps the text as typed, without them.</param>
public sealed record QueryExecutionRequest(
    Guid SessionId,
    string Sql,
    QueryExecutionMode Mode,
    int? CommandTimeoutSeconds,
    IReadOnlyDictionary<string, object?> Parameters,
    string? ConfirmationToken = null,
    int? MaxRows = null,
    bool RequireRead = false,
    IReadOnlyDictionary<string, string>? Variables = null);

/// <summary>What the user must confirm before a command runs (ADR-MDA-015).</summary>
/// <param name="Token">Single-use token to send back with the same request.</param>
/// <param name="Target">The object the command affects, when known.</param>
/// <param name="Intent">What the command does: <c>Write</c>, <c>SchemaChange</c>, <c>Administrative</c> or <c>Unknown</c>.</param>
/// <param name="Destructive">Whether it removes data or objects.</param>
/// <param name="Production">Whether the connection is a production one.</param>
/// <param name="ExpiresAtUtc">When the token stops being valid.</param>
public sealed record ConfirmationRequestDto(
    string Token,
    string? Target,
    string Intent,
    bool Destructive,
    bool Production,
    DateTimeOffset ExpiresAtUtc)
{
    /// <summary>With automatic commit off, this command commits on the server what is pending (ADR-MDA-089).</summary>
    public bool ImplicitCommit { get; init; }
}

/// <summary>A result-set column.</summary>
/// <param name="Name">Column name.</param>
/// <param name="DataType">Provider type name.</param>
/// <param name="IsNullable">Whether the column accepts nulls, if known.</param>
public sealed record QueryColumnDto(string Name, string DataType, bool? IsNullable);

/// <summary>A bounded page of a result set.</summary>
/// <param name="Columns">Columns.</param>
/// <param name="Rows">Rows of this page.</param>
/// <param name="ContinuationToken">Token of the next page, when paging is supported.</param>
/// <param name="HasMoreRows">Whether rows beyond this page exist.</param>
public sealed record QueryResultPageDto(
    IReadOnlyList<QueryColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    string? ContinuationToken,
    bool HasMoreRows);

/// <summary>Outcome of one statement of a script (RF-MDA-022).</summary>
/// <param name="Index">Zero-based position among the statements that ran.</param>
/// <param name="Start">Offset of the statement in <see cref="QueryExecutionRequest.Sql"/>.</param>
/// <param name="Length">Length of the statement text.</param>
/// <param name="Succeeded">Whether the server accepted it.</param>
/// <param name="DurationMilliseconds">Time spent on this statement, including reading its first pages.</param>
/// <param name="RowsAffected">Rows affected, if reported.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="ErrorMessage">Error message, on failure.</param>
/// <param name="ResultPages">First page of each result set of this statement.</param>
public sealed record StatementResultDto(
    int Index,
    int Start,
    int Length,
    bool Succeeded,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<QueryResultPageDto> ResultPages);

/// <summary>
/// Summary of an execution. A command the server rejects is a normal outcome with
/// <see cref="Succeeded"/> false; cancellation and invalid requests are failed results instead.
/// </summary>
/// <param name="OperationId">Operation identifier, for history and audit.</param>
/// <param name="Succeeded">Whether the command succeeded.</param>
/// <param name="DurationMilliseconds">Total time, including reading the first pages.</param>
/// <param name="RowsAffected">Rows affected, if reported.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="ErrorMessage">Error message, on failure.</param>
/// <param name="ResultPages">First page of each result set of the whole script, up to the global limit.</param>
/// <param name="Statements">One entry per statement that ran. A script stops at the first failure, so the last one may be the failed one.</param>
/// <param name="Confirmation">Set (with <see cref="ErrorCode"/> <c>query.confirmation_required</c>) when nothing ran because the user must confirm first.</param>
public sealed record QueryExecutionSummaryDto(
    Guid OperationId,
    bool Succeeded,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<QueryResultPageDto> ResultPages,
    IReadOnlyList<StatementResultDto>? Statements = null,
    ConfirmationRequestDto? Confirmation = null)
{
    /// <summary>The connection had dropped and was opened again: the state of the server session was lost.</summary>
    public bool Reconnected { get; init; }
}
