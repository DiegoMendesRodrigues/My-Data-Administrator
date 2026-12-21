using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>One <see cref="CosmosClient"/> in Gateway mode (HTTPS only, no native component). No transactions in this read-only connector.</summary>
internal sealed class CosmosDbSession(CosmosClient client, string? database, SessionDescriptor descriptor) : IDatabaseSession
{
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0;

    public CosmosClient Client => client;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public string? Database => database;

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CosmosDbErrors.Unsupported("transactions")));

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CosmosDbErrors.Unsupported("transactions")));

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CosmosDbErrors.Unsupported("transactions")));

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            client.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
