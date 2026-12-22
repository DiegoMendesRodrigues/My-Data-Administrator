using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>One backup or restore that was run (ADR-MDA-046). No command text and no secret.</summary>
/// <param name="Id">Row id (0 before it is saved).</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Kind"><c>backup</c> or <c>restore</c>.</param>
/// <param name="Path">The file or folder the user named.</param>
/// <param name="Outcome"><c>succeeded</c>, <c>failed</c> or <c>cancelled</c>.</param>
/// <param name="Verified">Whether the check after the backup passed; <c>null</c> when there is none.</param>
/// <param name="ErrorCode">The error code of a failure.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="DurationMilliseconds">How long it took.</param>
public sealed record BackupRun(long Id, ConnectionId ConnectionId, string Kind, string Path, string Outcome, bool? Verified, string? ErrorCode, DateTimeOffset StartedAtUtc, long DurationMilliseconds);

/// <summary>Local history of backups and restores.</summary>
public interface IBackupRunRepository
{
    /// <summary>Saves a run.</summary>
    Task<Result<Unit>> AddAsync(BackupRun run, CancellationToken cancellationToken);

    /// <summary>Runs, newest first, of a connection or of all.</summary>
    Task<Result<IReadOnlyList<BackupRun>>> ListAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken);

    /// <summary>Removes runs before <paramref name="olderThanUtc"/>, then the oldest beyond <paramref name="maxEntries"/>.</summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
