using System.Data;
using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Session over one ADO.NET connection. Work runs one operation at a time; cancelling the token
/// cancels the running command through the driver, and disposing cancels it and closes the
/// connection.
/// </summary>
public class AdoNetSession : IDatabaseSession
{
    private static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private int _disposed;

    /// <summary>Creates a session over an open connection, which the session now owns.</summary>
    public AdoNetSession(DbConnection connection, SessionDescriptor descriptor, AdoNetProvider provider, bool readOnly)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(provider);
        Connection = connection;
        Descriptor = descriptor;
        Provider = provider;
        ReadOnly = readOnly;
    }

    /// <inheritdoc />
    public SessionDescriptor Descriptor { get; }

    /// <summary>The provider that opened the session.</summary>
    public AdoNetProvider Provider { get; }

    /// <summary>Whether the profile asked for a read-only session.</summary>
    public bool ReadOnly { get; }

    /// <inheritdoc />
    public bool IsOpen => Volatile.Read(ref _disposed) == 0 && Connection.State == ConnectionState.Open;

    /// <summary>Whether disposing has started: a command still running is being interrupted.</summary>
    internal bool Disposing => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// Whether the driver's async methods block the calling thread (embedded engines): the work
    /// then runs on the thread pool so callers, such as the UI, never wait on it.
    /// </summary>
    protected virtual bool BlockingDriver => false;

    /// <summary>The underlying connection; use it only inside <see cref="RunAsync{T}"/>.</summary>
    protected DbConnection Connection { get; }

    /// <summary>The open explicit transaction, if any.</summary>
    protected DbTransaction? Transaction { get; private set; }

    /// <inheritdoc />
    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var isolation = Provider.ParseIsolationLevel(options.IsolationLevel);
        if (isolation.IsFailure)
        {
            return Task.FromResult(Result.Failure(isolation.Error));
        }

        return RunAsync<Unit>(
            async (connection, transaction, token) =>
            {
                if (transaction is not null)
                {
                    return Provider.TransactionOpen;
                }

                Transaction = await connection.BeginTransactionAsync(isolation.Value, token).ConfigureAwait(false);
                return Unit.Value;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) => EndTransactionAsync(commit: true, cancellationToken);

    /// <inheritdoc />
    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) => EndTransactionAsync(commit: false, cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> with exclusive use of the connection. Driver exceptions become
    /// errors; cancellation by the caller becomes <see cref="Error.Cancelled"/>.
    /// </summary>
    public async Task<Result<T>> RunAsync<T>(
        Func<DbConnection, DbTransaction?, CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (!IsOpen)
        {
            return Provider.SessionClosed;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Error.Cancelled;
        }

        try
        {
            if (!IsOpen)
            {
                return Provider.SessionClosed;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                var token = linked.Token;
                return BlockingDriver
                    ? await Task.Run(() => work(Connection, Transaction, token), CancellationToken.None).ConfigureAwait(false)
                    : await work(Connection, Transaction, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (linked.IsCancellationRequested && ex is OperationCanceledException or DbException)
            {
                return cancellationToken.IsCancellationRequested ? Error.Cancelled : Provider.SessionClosed;
            }
            catch (DbException ex)
            {
                return Provider.MapException(ex);
            }
            catch (Exception ex) when (Provider.MapOtherException(ex) is { } error)
            {
                return error;
            }
            catch (InvalidOperationException) when (!IsOpen)
            {
                return Provider.SessionClosed;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        var entered = await _gate.WaitAsync(DisposeWait).ConfigureAwait(false);
        try
        {
            if (Transaction is not null)
            {
                await Transaction.DisposeAsync().ConfigureAwait(false);
                Transaction = null;
            }

            await Connection.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            if (entered)
            {
                _gate.Release();
            }

            _closing.Dispose();
            GC.SuppressFinalize(this);
        }
    }

    private Task<Result<Unit>> EndTransactionAsync(bool commit, CancellationToken cancellationToken) =>
        RunAsync<Unit>(
            async (_, transaction, token) =>
            {
                if (transaction is null)
                {
                    return Provider.NoTransaction;
                }

                try
                {
                    if (commit)
                    {
                        await transaction.CommitAsync(token).ConfigureAwait(false);
                    }
                    else
                    {
                        await transaction.RollbackAsync(token).ConfigureAwait(false);
                    }
                }
                finally
                {
                    await transaction.DisposeAsync().ConfigureAwait(false);
                    Transaction = null;
                }

                return Unit.Value;
            },
            cancellationToken);
}
