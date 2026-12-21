using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>One multiplexer. The driver is asynchronous and thread-safe; there are no transactions in this read-only connector.</summary>
internal sealed class RedisSession(IConnectionMultiplexer multiplexer, int? database, SessionDescriptor descriptor) : IDatabaseSession
{
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0 && multiplexer.IsConnected;

    public IConnectionMultiplexer Multiplexer => multiplexer;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public int? Database => database;

    public Task<Result<Unit>> BeginTransactionAsync(Application.Abstractions.Connectors.TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(RedisErrors.Unsupported("transactions")));

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(RedisErrors.Unsupported("transactions")));

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(RedisErrors.Unsupported("transactions")));

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await multiplexer.DisposeAsync().ConfigureAwait(false);
        }
    }
}
