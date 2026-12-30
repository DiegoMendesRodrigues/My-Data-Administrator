using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Session of a read-only connector: it has no transactions, and closes its client only once.</summary>
/// <param name="descriptor">Public description.</param>
/// <param name="readOnly">Whether the profile is read-only.</param>
/// <param name="unsupported">Builds the connector's error for something it does not support.</param>
public abstract class ReadOnlyDatabaseSession(SessionDescriptor descriptor, bool readOnly, Func<string, Error> unsupported) : IDatabaseSession
{
    private int _disposed;

    /// <inheritdoc />
    public SessionDescriptor Descriptor { get; } = descriptor;

    /// <summary>Whether the profile is read-only: nothing is written then, whatever the caller asks (ADR-MDA-080, ADR-MDA-096).</summary>
    public bool ReadOnly => readOnly;

    /// <inheritdoc />
    public virtual bool IsOpen => Volatile.Read(ref _disposed) == 0;

    /// <inheritdoc />
    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) => NoTransactionsAsync();

    /// <inheritdoc />
    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) => NoTransactionsAsync();

    /// <inheritdoc />
    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) => NoTransactionsAsync();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await CloseAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the client; called once.</summary>
    protected abstract ValueTask CloseAsync();

    private Task<Result<Unit>> NoTransactionsAsync() => Task.FromResult(Result.Failure(unsupported("transactions")));

    /// <inheritdoc />
    public bool InTransaction => false;
}
