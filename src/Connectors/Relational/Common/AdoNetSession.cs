using System.Data;
using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Session over one ADO.NET connection. Work runs one operation at a time; cancelling the token
/// cancels the running command through the driver, and disposing cancels it and closes the
/// connection.
/// </summary>
public class AdoNetSession : IReconnectableSession
{
    private static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private int _disposed;
    private int _reconnected;
    private long _lastUsed;
    private bool _suspect;
    private bool _typedOpen;
    private bool _manualCommit;
    private ConnectionOptionsSource? _optionsSource;
    private ITimer? _keepAlive;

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
    public bool IsOpen => Volatile.Read(ref _disposed) == 0 && (CanReconnect || Connection.State == ConnectionState.Open);

    /// <inheritdoc />
    public bool InTransaction => Transaction is not null && !IsOver(Transaction) && Connection.State == ConnectionState.Open;

    // Npgsql disposes the transaction of a broken connection, and then even asking for its connection throws.
    private static bool IsOver(DbTransaction transaction)
    {
        try
        {
            return transaction.Connection is null;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>Opens a new connection with the settings of this session; set by the factory.</summary>
    internal Func<ConnectionOptions, CancellationToken, Task<Result<DbConnection>>>? Reopen { get; set; }

    /// <summary>Clock of the keep-alive.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Idle time after which the connection is checked before it is used.</summary>
    internal TimeSpan IdleBeforeCheck { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How often an idle connection is pinged so that the server does not drop it.</summary>
    internal TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(45);

    // An embedded engine keeps data in the connection (":memory:") and has no server to drop it.
    private bool CanReconnect => Reopen is not null && _optionsSource is not null && !BlockingDriver;

    /// <inheritdoc />
    public void AttachReconnection(ConnectionOptionsSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _optionsSource = source;
        if (CanReconnect)
        {
            _lastUsed = Clock.GetTimestamp();
            _keepAlive = Clock.CreateTimer(_ => _ = KeepAliveAsync(), null, KeepAliveInterval, KeepAliveInterval);
        }
    }

    /// <inheritdoc />
    public bool ConsumeReconnected() => Interlocked.Exchange(ref _reconnected, 0) != 0;

    /// <summary>Whether disposing has started: a command still running is being interrupted.</summary>
    internal bool Disposing => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// Whether the driver's async methods block the calling thread (embedded engines): the work
    /// then runs on the thread pool so callers, such as the UI, never wait on it.
    /// </summary>
    protected virtual bool BlockingDriver => false;

    /// <summary>The underlying connection; use it only inside <see cref="RunAsync{T}"/>.</summary>
    protected DbConnection Connection { get; private set; }

    /// <summary>The open explicit transaction, if any.</summary>
    protected DbTransaction? Transaction { get; private set; }

    // Opened by what the user typed: the driver knows nothing of it.
    private bool TypedTransaction => _typedOpen || _manualCommit;

    /// <summary>Before a typed statement is sent: if the connection breaks while it runs, the doubt stays on the safe side.</summary>
    internal void BeforeStatement(TransactionEffect effect)
    {
        _typedOpen |= effect == TransactionEffect.Begins;
        _manualCommit |= effect == TransactionEffect.ManualCommitOn;
    }

    /// <summary>After a typed statement succeeded.</summary>
    internal void AfterStatement(TransactionEffect effect)
    {
        _typedOpen &= effect is not (TransactionEffect.Ends or TransactionEffect.ManualCommitOff);
        _manualCommit &= effect != TransactionEffect.ManualCommitOff;
    }

    /// <summary>What the server itself says about the transaction, where it can be asked.</summary>
    public void ReportTransaction(bool open)
    {
        _typedOpen = open;
        _manualCommit = false;
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var isolation = Provider.ParseIsolationLevel(options.IsolationLevel);
        if (isolation.IsFailure)
        {
            return isolation.Error;
        }

        var sent = false;
        var begun = await BeginAsync().ConfigureAwait(false);

        // Starting a transaction changes nothing: when the connection breaks right there, it starts once more on a new one.
        return sent && CanReconnect && !Disposing && begun is { IsFailure: true, Error.Category: ErrorCategory.Network }
            ? await BeginAsync().ConfigureAwait(false)
            : begun;

        Task<Result<Unit>> BeginAsync() => RunAsync<Unit>(
            async (connection, transaction, token) =>
            {
                sent = true;
                if (transaction is not null || TypedTransaction)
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
                if (CanReconnect && (await EnsureConnectedAsync(token).ConfigureAwait(false)) is { IsFailure: true } lost)
                {
                    return lost.Error;
                }

                var result = BlockingDriver
                    ? await Task.Run(() => work(Connection, Transaction, token), CancellationToken.None).ConfigureAwait(false)
                    : await work(Connection, Transaction, token).ConfigureAwait(false);
                return result is { IsFailure: true, Error.Category: ErrorCategory.Network }
                    ? await LostAsync<T>(result.Error).ConfigureAwait(false)
                    : result;
            }
            catch (Exception ex) when (linked.IsCancellationRequested && ex is OperationCanceledException or DbException)
            {
                return cancellationToken.IsCancellationRequested ? Error.Cancelled : Provider.SessionClosed;
            }
            catch (DbException ex)
            {
                return await LostAsync<T>(Checked(Provider.MapException(ex))).ConfigureAwait(false);
            }
            catch (Exception ex) when (Provider.MapOtherException(ex) is { } error)
            {
                return await LostAsync<T>(Checked(error)).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (!IsOpen || Connection.State != ConnectionState.Open)
            {
                // Drivers also report a broken connection this way (MySqlProtocolException): the session itself is still there.
                return Disposing || !CanReconnect
                    ? Provider.SessionClosed
                    : await LostAsync<T>(Checked(Provider.ConnectionLost(ex.Message))).ConfigureAwait(false);
            }
        }
        finally
        {
            _lastUsed = Clock.GetTimestamp();
            _gate.Release();
        }
    }

    /// <summary>Pings the idle connection and opens it again when it was dropped; nothing runs while an operation does.</summary>
    internal async Task KeepAliveAsync()
    {
        if (Volatile.Read(ref _disposed) != 0 || !await _gate.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            // A transaction is the user's: its loss is reported by the next operation, not repaired here.
            if (Volatile.Read(ref _disposed) == 0 && Transaction is null && !TypedTransaction)
            {
                await EnsureConnectedAsync(_closing.Token).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Best effort on a timer: the next operation reports what is wrong.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        finally
        {
            _gate.Release();
        }
    }

    // Called with the gate held.
    private async Task<Result<Unit>> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        var alive = Connection.State == ConnectionState.Open;
        if (alive && Transaction is null && !TypedTransaction && (_suspect || Clock.GetElapsedTime(_lastUsed) >= IdleBeforeCheck))
        {
            alive = await PingAsync(cancellationToken).ConfigureAwait(false);
        }

        if (alive)
        {
            _suspect = false;
            return Result.Success();
        }

        if (Transaction is not null)
        {
            await DiscardAsync(Transaction).ConfigureAwait(false);
            Transaction = null;
            return Provider.ConnectionLostInTransaction;
        }

        if (TypedTransaction)
        {
            ReportTransaction(open: false);
            return Provider.ConnectionLostInTransaction;
        }

        var reopen = Reopen!;
        var reopened = await _optionsSource!(
            async options =>
            {
                var opened = await reopen(options, cancellationToken).ConfigureAwait(false);
                if (opened.IsFailure)
                {
                    return opened.Error;
                }

                var dropped = Connection;
                Connection = opened.Value;
                await DiscardAsync(dropped).ConfigureAwait(false);
                return Result.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (reopened.IsSuccess)
        {
            _lastUsed = Clock.GetTimestamp();
            _suspect = false;
            Interlocked.Exchange(ref _reconnected, 1);
        }

        return reopened;
    }

    // A network failure may leave the driver saying "open": the next operation pings first.
    private Error Checked(Error error)
    {
        _suspect |= error.Category == ErrorCategory.Network;
        return error;
    }

    // A network failure inside a transaction: what was pending is gone, and that is what is told. A typed one also has its
    // connection closed, so that the server undoes it; the next operation opens another.
    private async Task<Result<T>> LostAsync<T>(Error error)
    {
        if (error.Category != ErrorCategory.Network || !CanReconnect)
        {
            return error;
        }

        if (Transaction is { } pending && Connection.State != ConnectionState.Open)
        {
            await DiscardAsync(pending).ConfigureAwait(false);
            Transaction = null;
            return Provider.ConnectionLostInTransaction;
        }

        if (!TypedTransaction)
        {
            return error;
        }

        try
        {
            await Connection.CloseAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A broken connection can fail even to be closed.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        ReportTransaction(open: false);
        return Provider.ConnectionLostInTransaction;
    }

    private async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var command = Connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = Provider.PingCommandText;
                command.CommandTimeout = 10;
                await command.ExecuteScalarAsync(timeout.Token).ConfigureAwait(false);
            }

            return true;
        }
#pragma warning disable CA1031 // Any failure of a SELECT of a constant means the connection is not usable.
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    // A dead connection (or its transaction) can fail even to be disposed.
    private static async Task DiscardAsync(IAsyncDisposable resource)
    {
        try
        {
            await resource.DisposeAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_keepAlive is not null)
        {
            await _keepAlive.DisposeAsync().ConfigureAwait(false);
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
                catch (InvalidOperationException) when (IsOver(transaction))
                {
                    // The server had already ended it (a deadlock, XACT_ABORT).
                    return Provider.NoTransaction;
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
