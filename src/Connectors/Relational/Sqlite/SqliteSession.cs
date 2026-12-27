using System.Data;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>One open SQLite connection. Calls on it are serialized by <see cref="RunAsync{T}"/>.</summary>
internal sealed class SqliteSession(SqliteConnection connection, SessionDescriptor descriptor) : IDatabaseSession
{
    /// <summary>Virtual machine instructions between two cancellation checks.</summary>
    private const int ProgressInstructions = 1000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SqliteTransaction? _transaction;
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0 && connection.State == ConnectionState.Open;

    // SQLite keeps the object after a ROLLBACK of its own, but the connection is back to committing on its own.
    public bool InTransaction => _transaction?.Connection is not null;

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        IsolationLevel isolation;
        switch (options.IsolationLevel?.Trim().ToUpperInvariant())
        {
            case null or "" or "SERIALIZABLE":
                isolation = IsolationLevel.Serializable;
                break;
            case "READ UNCOMMITTED":
                isolation = IsolationLevel.ReadUncommitted;
                break;
            default:
                return Task.FromResult(Result.Failure(SqliteErrors.IsolationUnsupported(options.IsolationLevel!)));
        }

        return RunAsync<Unit>(
            (conn, _) =>
            {
                if (_transaction is not null)
                {
                    return SqliteErrors.TransactionOpen;
                }

                _transaction = conn.BeginTransaction(isolation, deferred: true);
                return Unit.Value;
            },
            cancellationToken);
    }

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        EndTransactionAsync(commit: true, cancellationToken);

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        EndTransactionAsync(commit: false, cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> on a pool thread with exclusive use of the connection, so the
    /// caller (often the UI thread) never blocks on the synchronous driver. Cancellation interrupts
    /// the running statement.
    /// </summary>
    public async Task<Result<T>> RunAsync<T>(
        Func<SqliteConnection, SqliteTransaction?, Result<T>> work,
        CancellationToken cancellationToken)
    {
        if (!IsOpen)
        {
            return SqliteErrors.SessionClosed;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Error.Cancelled;
        }
        catch (ObjectDisposedException)
        {
            return SqliteErrors.SessionClosed;
        }

        try
        {
            if (!IsOpen)
            {
                return SqliteErrors.SessionClosed;
            }

            using var interrupt = cancellationToken.Register(Interrupt);
            return await Task.Run(
                () =>
                {
                    // The progress handler also catches a cancellation that lands before the
                    // statement starts, which sqlite3_interrupt alone would miss.
                    var handle = connection.Handle!;
                    SQLitePCL.raw.sqlite3_progress_handler(
                        handle,
                        ProgressInstructions,
                        _ => cancellationToken.IsCancellationRequested || Volatile.Read(ref _disposed) != 0 ? 1 : 0,
                        null);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return work(connection, _transaction);
                    }
                    catch (SqliteException ex)
                    {
                        return SqliteErrors.From(ex, cancellationToken.IsCancellationRequested);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return Error.Cancelled;
                    }
                    finally
                    {
                        SQLitePCL.raw.sqlite3_progress_handler(handle, 0, null, null);
                    }
                },
                CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Stop a running statement, then wait for it to leave before closing the connection.
        Interrupt();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_transaction is not null)
            {
                await _transaction.DisposeAsync().ConfigureAwait(false);
                _transaction = null;
            }

            await connection.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private Task<Result<Unit>> EndTransactionAsync(bool commit, CancellationToken cancellationToken) =>
        RunAsync<Unit>(
            (_, transaction) =>
            {
                if (transaction is null)
                {
                    return SqliteErrors.NoTransaction;
                }

                try
                {
                    if (commit)
                    {
                        transaction.Commit();
                    }
                    else
                    {
                        transaction.Rollback();
                    }
                }
                finally
                {
                    transaction.Dispose();
                    _transaction = null;
                }

                return Unit.Value;
            },
            cancellationToken);

    private void Interrupt()
    {
        var handle = connection.Handle;
        if (handle is not null && !handle.IsInvalid)
        {
            SQLitePCL.raw.sqlite3_interrupt(handle);
        }
    }
}
