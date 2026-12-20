using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of the audit trail (ADR-MDA-016).</summary>
public interface IAuditRepository
{
    /// <summary>Adds an event.</summary>
    Task<Result<Unit>> AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken);

    /// <summary>Lists events, newest first.</summary>
    Task<Result<IReadOnlyList<AuditEvent>>> ListAsync(int skip, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Removes events before <paramref name="olderThanUtc"/>, then the oldest ones beyond
    /// <paramref name="maxEntries"/>. Returns how many were removed.
    /// </summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
