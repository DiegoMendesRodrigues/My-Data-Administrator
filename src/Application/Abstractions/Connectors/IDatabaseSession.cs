using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// An open connection owned by the session manager. Never registered as a singleton and never
/// held by the presentation layer.
/// </summary>
public interface IDatabaseSession : IAsyncDisposable
{
    /// <summary>Public description.</summary>
    SessionDescriptor Descriptor { get; }

    /// <summary>Whether the session can still be used.</summary>
    bool IsOpen { get; }

    /// <summary>Whether the transaction started here is still alive: false when the server ended it on its own.</summary>
    bool InTransaction { get; }

    /// <summary>Starts an explicit transaction.</summary>
    Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken);

    /// <summary>Commits the current transaction.</summary>
    Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken);

    /// <summary>Rolls back the current transaction.</summary>
    Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>Options of an explicit transaction.</summary>
/// <param name="IsolationLevel">Provider isolation level name, or the default.</param>
/// <param name="ReadOnly">Whether the transaction only reads.</param>
public sealed record TransactionOptions(string? IsolationLevel, bool ReadOnly);
