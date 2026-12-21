using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>One cluster connection. The driver is asynchronous and thread-safe; there are no transactions in this read-only connector.</summary>
internal sealed class CassandraSession(ICluster cluster, ISession session, string? keyspace, SessionDescriptor descriptor) : IDatabaseSession
{
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0;

    public ICluster Cluster => cluster;

    public ISession Driver => session;

    /// <summary>Keyspace of the profile; null when the profile names none.</summary>
    public string? Keyspace => keyspace;

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CassandraErrors.Unsupported("transactions")));

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CassandraErrors.Unsupported("transactions")));

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CassandraErrors.Unsupported("transactions")));

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await cluster.ShutdownAsync().ConfigureAwait(false);
        }
    }
}
