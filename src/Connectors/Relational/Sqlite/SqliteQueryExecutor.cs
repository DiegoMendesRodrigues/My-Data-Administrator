using System.Diagnostics;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Executes commands. The contract lists every result set before reading, so rows are buffered
/// up to <see cref="MaxBufferedRowsPerSet"/> per set (ADR-MDA-009); paged streaming of large
/// results comes with the result grid.
/// </summary>
internal sealed class SqliteQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    public const int MaxBufferedRowsPerSet = 10_001;
    public const int MaxResultSets = 100;
    public const int DefaultTimeoutSeconds = 30;

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (session is not SqliteSession sqlite)
        {
            return SqliteErrors.SessionMismatch;
        }

        progress?.Report(new OperationProgress("executing", null, null, null));
        var result = await sqlite.RunAsync(
            (connection, transaction) => Execute(connection, transaction, command, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        progress?.Report(new OperationProgress("completed", null, null, null));
        return result;
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);
        if (session is not SqliteSession sqlite)
        {
            return SqliteErrors.SessionMismatch;
        }

        return await sqlite.RunAsync(
            (connection, transaction) => Stream(connection, transaction, command, sink, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    // Runs on a pool thread of the session (no synchronization context), so waiting for the sink cannot deadlock.
    private static Result<StreamSummary> Stream(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        using var sqliteCommand = connection.CreateCommand();
        sqliteCommand.Transaction = transaction;
        sqliteCommand.CommandText = command.Text;
        sqliteCommand.CommandTimeout = command.TimeoutSeconds ?? DefaultTimeoutSeconds;
        foreach (var (name, value) in command.Parameters)
        {
            var parameterName = name.Length > 0 && name[0] is '@' or ':' or '$' ? name : "@" + name;
            sqliteCommand.Parameters.AddWithValue(parameterName, value ?? DBNull.Value);
        }

        using var reader = sqliteCommand.ExecuteReader();
        var columns = new ColumnDefinition[reader.FieldCount];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = new ColumnDefinition(reader.GetName(i), reader.GetDataTypeName(i), reader.GetFieldType(i), IsNullable: null);
        }

        sink.BeginAsync(columns, cancellationToken).AsTask().GetAwaiter().GetResult();
        var row = new object?[columns.Length];
        long rows = 0;
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows++;
            if (!sink.WriteRowAsync(row, cancellationToken).AsTask().GetAwaiter().GetResult())
            {
                return new StreamSummary(rows, Stopped: true);
            }
        }

        return new StreamSummary(rows, Stopped: false);
    }

    private static Result<QueryExecutionResult> Execute(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        DatabaseCommand command,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        using var sqliteCommand = connection.CreateCommand();
        sqliteCommand.Transaction = transaction;
        sqliteCommand.CommandText = command.Text;
        sqliteCommand.CommandTimeout = command.TimeoutSeconds ?? DefaultTimeoutSeconds;
        foreach (var (name, value) in command.Parameters)
        {
            var parameterName = name.Length > 0 && name[0] is '@' or ':' or '$' ? name : "@" + name;
            sqliteCommand.Parameters.AddWithValue(parameterName, value ?? DBNull.Value);
        }

        var resultSets = new List<QueryResultSet>();
        using (var reader = sqliteCommand.ExecuteReader())
        {
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.FieldCount == 0 || resultSets.Count == MaxResultSets)
                {
                    continue;
                }

                var columns = new ColumnDefinition[reader.FieldCount];
                for (var i = 0; i < columns.Length; i++)
                {
                    columns[i] = new ColumnDefinition(reader.GetName(i), reader.GetDataTypeName(i), reader.GetFieldType(i), IsNullable: null);
                }

                var rows = new List<IReadOnlyList<object?>>();
                while (rows.Count < MaxBufferedRowsPerSet && reader.Read())
                {
                    var row = new object?[columns.Length];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    }

                    rows.Add(row);
                }

                resultSets.Add(new QueryResultSet(columns, ToAsync(rows)));
            }
            while (reader.NextResult());

            var affected = reader.RecordsAffected;
            return new QueryExecutionResult(
                resultSets,
                affected < 0 ? null : affected,
                Stopwatch.GetElapsedTime(started),
                ProviderMessage: null);
        }
    }

#pragma warning disable CS1998 // Buffered rows exposed through the streaming contract.
    private static async IAsyncEnumerable<IReadOnlyList<object?>> ToAsync(List<IReadOnlyList<object?>> rows)
#pragma warning restore CS1998
    {
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
