using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of the audit trail (ADR-MDA-016).</summary>
public interface IAuditRepository
{
    /// <summary>Adds an event.</summary>
    Task<Result<Unit>> AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken);

    /// <summary>Lists events that match the filter, newest first. Null filters match everything.</summary>
    Task<Result<IReadOnlyList<AuditEvent>>> ListAsync(
        ConnectionId? connectionId, AuditOutcome? outcome, string? operationPrefix, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Counts the events that match the filter.</summary>
    Task<Result<int>> CountAsync(ConnectionId? connectionId, AuditOutcome? outcome, string? operationPrefix, CancellationToken cancellationToken);

    /// <summary>Deletes every event, or only those of one connection. Returns how many were removed.</summary>
    Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes events before <paramref name="olderThanUtc"/>, then the oldest ones beyond
    /// <paramref name="maxEntries"/>. Returns how many were removed.
    /// </summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
