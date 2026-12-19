using System.Data.Common;
using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Executes commands on an <see cref="AdoNetSession"/> with the async driver APIs, materializing up
/// to <see cref="AdoNetProvider.MaxBufferedRowsPerSet"/> rows per result set.
/// </summary>
public class AdoNetQueryExecutor : IQueryExecutor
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
            (connection, transaction, token) => ExecuteCoreAsync(adoNet, connection, transaction, command, token),
            cancellationToken).ConfigureAwait(false);
        progress?.Report(new OperationProgress("completed", null, null, null));

        // Some servers end an interrupted statement normally (MySQL SLEEP returns 1): a cancelled
        // request never returns its partial result.
        return result.IsSuccess && cancellationToken.IsCancellationRequested ? Error.Cancelled : result;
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
        return await ReadResultsAsync(dbCommand, stopEarly: transaction is null || !Provider.CancelAbortsTransaction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the driver command with bound parameters (never concatenated).</summary>
    protected DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction, DatabaseCommand command)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(command);
        var dbCommand = connection.CreateCommand();
        dbCommand.Transaction = transaction;
        dbCommand.CommandText = command.Text;
        dbCommand.CommandTimeout = command.TimeoutSeconds ?? AdoNetProvider.DefaultTimeoutSeconds;
        foreach (var (name, value) in command.Parameters)
        {
            var parameter = dbCommand.CreateParameter();
            parameter.ParameterName = Provider.ParameterName(name);
            parameter.Value = value ?? DBNull.Value;
            dbCommand.Parameters.Add(parameter);
        }

        return dbCommand;
    }

    /// <summary>
    /// Executes <paramref name="command"/> and buffers its result sets. With
    /// <paramref name="stopEarly"/>, a truncated result set cancels the rest of the command instead
    /// of draining it from the server (not inside a transaction when cancelling would abort it).
    /// </summary>
    protected async Task<Result<QueryExecutionResult>> ReadResultsAsync(DbCommand command, bool stopEarly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var started = Stopwatch.GetTimestamp();
        var resultSets = new List<QueryResultSet>();
        long? affected;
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
                    columns[i] = new ColumnDefinition(reader.GetName(i), reader.GetDataTypeName(i), reader.GetFieldType(i), null);
                }

                var rows = new List<IReadOnlyList<object?>>();
                while (rows.Count < AdoNetProvider.MaxBufferedRowsPerSet && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var row = new object?[columns.Length];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = Provider.ReadValue(reader, i);
                    }

                    rows.Add(row);
                }

                resultSets.Add(new QueryResultSet(columns, ToAsync(rows)));
                if (rows.Count == AdoNetProvider.MaxBufferedRowsPerSet && stopEarly)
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
