using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Executes commands on a session.</summary>
public interface IQueryExecutor
{
    /// <summary>
    /// Executes a command. Result-set rows must be consumed while the session is valid; the
    /// application layer materializes limited pages and never hands readers to the UI.
    /// </summary>
    Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}

/// <summary>Streaming read, for exports (RNF-MDA-007).</summary>
public interface IStreamingQueryExecutor
{
    /// <summary>
    /// Runs <paramref name="command"/> and gives the rows of its first result set to <paramref name="sink"/> as they
    /// arrive, without buffering them. Honours the read-only guard of the session like <see cref="IQueryExecutor"/>.
    /// </summary>
    Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken);
}

/// <summary>A command to execute.</summary>
/// <param name="Text">Command text.</param>
/// <param name="Parameters">Named parameters.</param>
/// <param name="TimeoutSeconds">Command timeout, or the connector default.</param>
/// <param name="IsReadOnlyIntent">Whether the command was classified as read-only.</param>
public sealed record DatabaseCommand(
    string Text,
    IReadOnlyDictionary<string, object?> Parameters,
    int? TimeoutSeconds,
    bool IsReadOnlyIntent)
{
    /// <summary>A command that only reads, without parameters and with the timeout of the connector.</summary>
    /// <param name="text">Command text.</param>
    public static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);

    /// <summary>
    /// Reads the answer to its end even after a result set is cut at the row limit, because something that matters comes
    /// after it (the plan of a measured statement).
    /// </summary>
    public bool ReadAllResultSets { get; init; }

    /// <summary>Rows of the first result set the executor discards: paging for a driver whose dialect is unknown (ODBC).</summary>
    public int SkipRows { get; init; }

    /// <summary>Most rows kept per result set, when the text itself cannot limit them.</summary>
    public int? MaxRows { get; init; }

    /// <summary>What the typed statement does to the transaction, so that a lost connection is never replaced in silence.</summary>
    public TransactionEffect TransactionEffect { get; init; }
}

/// <summary>Progress of a long operation.</summary>
/// <param name="Stage">Current stage.</param>
/// <param name="Completed">Completed units, if known.</param>
/// <param name="Total">Total units, if known.</param>
/// <param name="Message">Optional message, without sensitive data.</param>
public sealed record OperationProgress(string Stage, long? Completed, long? Total, string? Message);

/// <summary>Outcome of an executed command.</summary>
/// <param name="ResultSets">Result sets, possibly none.</param>
/// <param name="RowsAffected">Rows affected, if reported.</param>
/// <param name="Duration">Execution time reported by the connector.</param>
/// <param name="ProviderMessage">Informational message from the server, if any.</param>
public sealed record QueryExecutionResult(
    IReadOnlyList<QueryResultSet> ResultSets,
    long? RowsAffected,
    TimeSpan Duration,
    string? ProviderMessage);

/// <summary>A streamed result set.</summary>
/// <param name="Columns">Column definitions.</param>
/// <param name="Rows">Rows, streamed while the session is valid.</param>
public sealed record QueryResultSet(
    IReadOnlyList<ColumnDefinition> Columns,
    IAsyncEnumerable<IReadOnlyList<object?>> Rows)
{
    /// <summary>
    /// Identity of each row with its own types, when the connector can address one row again (document id, key name);
    /// never shown, logged or stored.
    /// </summary>
    public IReadOnlyList<string?>? RowIds { get; init; }

    /// <summary>A result set over rows that were already read.</summary>
    public static QueryResultSet FromRows(IReadOnlyList<ColumnDefinition> columns, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        new(columns, rows.ToAsyncEnumerable());
}

/// <summary>A result-set column.</summary>
/// <param name="Name">Column name.</param>
/// <param name="ProviderType">Type name as the provider reports it.</param>
/// <param name="ClrType">.NET type of the values.</param>
/// <param name="IsNullable">Whether the column accepts nulls, if known.</param>
public sealed record ColumnDefinition(string Name, string ProviderType, Type ClrType, bool? IsNullable);
