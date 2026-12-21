using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Two HTTP clients with the credentials of the profile: the cluster manager (buckets and scopes) and the query service.</summary>
internal sealed class CouchbaseSession(HttpClient management, HttpClient query, string? bucket, SessionDescriptor descriptor) : IDatabaseSession
{
    private int _disposed;

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => Volatile.Read(ref _disposed) == 0;

    public HttpClient Management => management;

    public HttpClient Query => query;

    /// <summary>Bucket of the profile; null when the profile names none.</summary>
    public string? Bucket => bucket;

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CouchbaseErrors.Unsupported("transactions")));

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CouchbaseErrors.Unsupported("transactions")));

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(CouchbaseErrors.Unsupported("transactions")));

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            management.Dispose();
            query.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
