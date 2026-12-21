using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of the history of schema synchronizations (ADR-MDA-026).</summary>
public interface IMigrationHistoryRepository
{
    /// <summary>Adds a run.</summary>
    Task<Result<Unit>> AddAsync(MigrationRun run, CancellationToken cancellationToken);

    /// <summary>Lists runs, newest first; a null connection lists every connection.</summary>
    Task<Result<IReadOnlyList<MigrationRun>>> ListAsync(ConnectionId? connectionId, int take, CancellationToken cancellationToken);

    /// <summary>Removes runs before <paramref name="olderThanUtc"/>, then the oldest ones beyond <paramref name="maxEntries"/>. Returns how many were removed.</summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
