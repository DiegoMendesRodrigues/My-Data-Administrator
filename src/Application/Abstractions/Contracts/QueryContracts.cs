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
/// <param name="Parameters">Named parameters.</param>
public sealed record QueryExecutionRequest(
    Guid SessionId,
    string Sql,
    QueryExecutionMode Mode,
    int? CommandTimeoutSeconds,
    IReadOnlyDictionary<string, object?> Parameters);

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
/// <param name="ResultPages">First page of each result set.</param>
public sealed record QueryExecutionSummaryDto(
    Guid OperationId,
    bool Succeeded,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<QueryResultPageDto> ResultPages);
