using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IBackupRunRepository"/>.</summary>
internal sealed class BackupRunRepository(MdaDbContext db) : IBackupRunRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<Unit>> AddAsync(BackupRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        db.BackupRuns.Add(new BackupRunRecord
        {
            ConnectionId = run.ConnectionId.Value.ToString("D"),
            Kind = run.Kind,
            Path = run.Path,
            Outcome = run.Outcome,
            Verified = run.Verified,
            ErrorCode = run.ErrorCode,
            StartedAtUtc = Format(run.StartedAtUtc),
            DurationMilliseconds = run.DurationMilliseconds,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return new Error("storage.write_failed", "The backup history could not be saved.", ErrorCategory.LocalStorage, $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    public async Task<Result<IReadOnlyList<BackupRun>>> ListAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken)
    {
        var query = db.BackupRuns.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query.OrderByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id).Take(max).ToListAsync(cancellationToken);
        return records.Select(r => new BackupRun(
            r.Id, new ConnectionId(Guid.Parse(r.ConnectionId)), r.Kind, r.Path, r.Outcome, r.Verified, r.ErrorCode,
            DateTimeOffset.ParseExact(r.StartedAtUtc, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
            r.DurationMilliseconds)).ToArray();
    }

    public async Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.BackupRuns.Where(x => string.Compare(x.StartedAtUtc, cutoff) < 0).ExecuteDeleteAsync(cancellationToken);
        var boundary = await db.BackupRuns.OrderByDescending(x => x.Id).Skip(maxEntries - 1).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
        var byCount = boundary is { } last ? await db.BackupRuns.Where(x => x.Id < last).ExecuteDeleteAsync(cancellationToken) : 0;
        return byAge + byCount;
    }

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
