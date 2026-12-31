using System.Data.Common;
using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Executes commands on an <see cref="AdoNetSession"/> with the async driver APIs, materializing up
/// to <see cref="AdoNetProvider.MaxBufferedRowsPerSet"/> rows per result set.
/// </summary>
public class AdoNetQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Creates the executor for the sessions of <paramref name="provider"/>.</summary>
    public AdoNetQueryExecutor(AdoNetProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        Provider = provider;
    }

    /// <summary>The provider whose sessions this executor accepts.</summary>
    protected AdoNetProvider Provider { get; }

    /// <inheritdoc />
    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, Provider))
        {
            return Provider.SessionMismatch;
        }

        progress?.Report(new OperationProgress("executing", null, null, null));
        var result = await adoNet.RunAsync(
            async (connection, transaction, token) =>
            {
                adoNet.BeforeStatement(command.TransactionEffect);
                var succeeded = false;
                try
                {
                    var executed = await ExecuteCoreAsync(adoNet, connection, transaction, command, token).ConfigureAwait(false);
                    succeeded = executed.IsSuccess;
                    return executed;
                }
                finally
                {
                    await SettleTransactionAsync(adoNet, connection, transaction, command, succeeded).ConfigureAwait(false);
                }
            },
            cancellationToken).ConfigureAwait(false);
        progress?.Report(new OperationProgress("completed", null, null, null));
        return Interrupted(adoNet, result, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, Provider))
        {
            return Provider.SessionMismatch;
        }

        var result = await adoNet.RunAsync(
            (connection, transaction, token) => StreamCoreAsync(adoNet, connection, transaction, command, sink, token),
            cancellationToken).ConfigureAwait(false);
        return Interrupted(adoNet, result, cancellationToken);
    }

    // Some servers end an interrupted statement normally (MySQL SLEEP returns 1): a request cancelled
    // by the caller or by closing the session never returns its partial result.
    private Result<T> Interrupted<T>(AdoNetSession session, Result<T> result, CancellationToken cancellationToken)
    {
        if (!result.IsSuccess)
        {
            return result;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        return session.Disposing ? Provider.SessionClosed : result;
    }

    /// <summary>Streams the command; override to wrap it (a read-only guard, a driver that ignores tokens).</summary>
    protected virtual async Task<Result<StreamSummary>> StreamCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        await using var dbCommand = CreateCommand(connection, transaction, command);
        return await StreamReaderAsync(dbCommand, sink, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the first result set of <paramref name="command"/> row by row into <paramref name="sink"/>.</summary>
    protected async Task<Result<StreamSummary>> StreamReaderAsync(DbCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);
        await using var registration = RegisterCancel(command, cancellationToken);
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var stopped = false;
        long rows = 0;
        try
        {
            var columns = new ColumnDefinition[reader.FieldCount];
            for (var i = 0; i < columns.Length; i++)
            {
                columns[i] = new ColumnDefinition(reader.GetName(i), reader.GetDataTypeName(i), Provider.FieldType(reader, i), null);
            }

            await sink.BeginAsync(columns, cancellationToken).ConfigureAwait(false);
            var row = new object?[columns.Length];
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                for (var i = 0; i < row.Length; i++)
                {
                    row[i] = Provider.ReadStreamValue(reader, i);
                }

                rows++;
                if (!await sink.WriteRowAsync(row, cancellationToken).ConfigureAwait(false))
                {
                    stopped = true;
                    break;
                }
            }
        }
        finally
        {
            if (stopped)
            {
                command.Cancel();
            }

            try
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }
            catch (DbException) when (stopped)
            {
                // The server reports the cancellation of the rest of the command; the rows already given stand.
            }
        }

        return new StreamSummary(rows, stopped);
    }

    private CancellationTokenRegistration RegisterCancel(DbCommand command, CancellationToken cancellationToken) =>
        Provider.CancelWithCommand
            ? cancellationToken.Register(static state => TryCancel((DbCommand)state!), command)
            : default;

    private static void TryCancel(DbCommand command)
    {
        try
        {
            command.Cancel();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ObjectDisposedException)
        {
            // The command already finished.
        }
    }

    /// <summary>Records what a typed statement left of the transaction; override where the server can be asked.</summary>
    protected virtual Task SettleTransactionAsync(
        AdoNetSession session, DbConnection connection, DbTransaction? transaction, DatabaseCommand command, bool succeeded)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        if (succeeded)
        {
            session.AfterStatement(command.TransactionEffect);
        }

        return Task.CompletedTask;
    }

    /// <summary>Runs the command; override to wrap it (for example in a read-only guard).</summary>
    protected virtual async Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        await using var dbCommand = CreateCommand(connection, transaction, command);
        var stopEarly = !command.ReadAllResultSets && (transaction is null || !Provider.CancelAbortsTransaction);
        return await ReadResultsAsync(dbCommand, stopEarly, cancellationToken, command.SkipRows, command.MaxRows).ConfigureAwait(false);
    }

    /// <summary>Creates the driver command with bound parameters (never concatenated).</summary>
    protected DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction, DatabaseCommand command)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(command);
        var dbCommand = connection.CreateCommand();
        dbCommand.Transaction = transaction;
        dbCommand.CommandText = Provider.PrepareCommandText(command.Text);
        dbCommand.CommandTimeout = command.TimeoutSeconds ?? AdoNetProvider.DefaultTimeoutSeconds;
        Provider.ConfigureCommand(dbCommand);
        foreach (var (name, value) in command.Parameters)
        {
            var parameter = dbCommand.CreateParameter();
            parameter.ParameterName = Provider.ParameterName(name);
            var bound = Provider.NormalizeParameter(value);
            parameter.Value = bound ?? DBNull.Value;
            Provider.ConfigureParameter(parameter, bound);
            dbCommand.Parameters.Add(parameter);
        }

        Provider.ConfigureBoundCommand(dbCommand);

        return dbCommand;
    }

    /// <summary>
    /// Executes <paramref name="command"/> and buffers its result sets. With
    /// <paramref name="stopEarly"/>, a truncated result set cancels the rest of the command instead
    /// of draining it from the server (not inside a transaction when cancelling would abort it).
    /// </summary>
    protected async Task<Result<QueryExecutionResult>> ReadResultsAsync(
        DbCommand command, bool stopEarly, CancellationToken cancellationToken, int skipRows = 0, int? maxRows = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        var started = Stopwatch.GetTimestamp();
        var resultSets = new List<QueryResultSet>();
        long? affected;
        await using var registration = RegisterCancel(command, cancellationToken);
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var truncated = false;
        try
        {
            do
            {
                if (reader.FieldCount == 0 || resultSets.Count == AdoNetProvider.MaxResultSets)
                {
                    continue;
                }

                var columns = new ColumnDefinition[reader.FieldCount];
                for (var i = 0; i < columns.Length; i++)
                {
                    columns[i] = new ColumnDefinition(reader.GetName(i), reader.GetDataTypeName(i), Provider.FieldType(reader, i), null);
                }

                while (skipRows > 0 && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    skipRows--;
                }

                var rows = new List<IReadOnlyList<object?>>();
                var limit = Math.Min(maxRows ?? AdoNetProvider.MaxBufferedRowsPerSet, AdoNetProvider.MaxBufferedRowsPerSet);
                while (rows.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var row = new object?[columns.Length];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = Provider.ReadValue(reader, i);
                    }

                    rows.Add(row);
                }

                resultSets.Add(QueryResultSet.FromRows(columns, rows));
                if (rows.Count == limit && stopEarly)
                {
                    truncated = true;
                    break;
                }
            }
            while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));

            affected = truncated || reader.RecordsAffected < 0 ? null : reader.RecordsAffected;
        }
        finally
        {
            if (truncated)
            {
                command.Cancel();
            }

            try
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }
            catch (DbException) when (truncated)
            {
                // The server reports the cancellation of the rest of the command; the buffered rows stand.
            }
        }

        return new QueryExecutionResult(resultSets, affected, Stopwatch.GetElapsedTime(started), ProviderMessage: null);
    }

    /// <summary>
    /// Undoes the transaction that guards a command of a read-only session. It may have ended already: a statement that committed,
    /// or a broken connection.
    /// </summary>
    /// <param name="guard">Transaction started for the command.</param>
    protected static async Task RollbackGuardAsync(DbTransaction guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        try
        {
            await guard.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            // Nothing left to undo.
        }
    }
}
