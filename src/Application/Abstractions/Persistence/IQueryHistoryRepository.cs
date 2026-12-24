using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of the SQL history (ADR-MDA-006).</summary>
public interface IQueryHistoryRepository
{
    /// <summary>Adds an entry.</summary>
    Task<Result<Unit>> AddAsync(QueryHistoryEntry entry, CancellationToken cancellationToken);

    /// <summary>Lists entries, newest first, optionally of one connection.</summary>
    Task<Result<IReadOnlyList<QueryHistoryEntry>>> ListAsync(
        ConnectionId? connectionId, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Counts the entries, optionally of one connection.</summary>
    Task<Result<int>> CountAsync(ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>Deletes an entry; a missing entry fails with <see cref="ErrorCategory.NotFound"/>.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Deletes every entry, or only those of one connection. Returns how many were removed.</summary>
    Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes entries executed before <paramref name="olderThanUtc"/>, then the oldest ones beyond
    /// <paramref name="maxEntries"/>. Returns how many were removed.
    /// </summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
