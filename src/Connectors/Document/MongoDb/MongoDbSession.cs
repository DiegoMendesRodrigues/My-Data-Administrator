using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>One MongoDB client. The driver is asynchronous and thread-safe; there are no transactions in this read-only connector.</summary>
internal sealed class MongoDbSession(IMongoClient client, string? database, SessionDescriptor descriptor) : IDatabaseSession
{
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0;

    public IMongoClient Client => client;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public string? Database => database;

    public Task<Result<Unit>> BeginTransactionAsync(Application.Abstractions.Connectors.TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(MongoDbErrors.Unsupported("transactions")));

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(MongoDbErrors.Unsupported("transactions")));

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(MongoDbErrors.Unsupported("transactions")));

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            client.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
