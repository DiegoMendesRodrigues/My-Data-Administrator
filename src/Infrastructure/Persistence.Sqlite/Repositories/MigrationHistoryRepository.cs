using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Migration;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IMigrationHistoryRepository"/>.</summary>
internal sealed class MigrationHistoryRepository(MdaDbContext db) : IMigrationHistoryRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<Unit>> AddAsync(MigrationRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        db.MigrationRuns.Add(new MigrationRunRecord
        {
            Id = run.Id.ToString("D"),
            ConnectionId = run.ConnectionId?.Value.ToString("D"),
            StartedAtUtc = Format(run.StartedAtUtc),
            Status = run.Status.ToString(),
            StepsTotal = run.StepsTotal,
            StepsApplied = run.StepsApplied,
            Destructive = run.Destructive,
            ScriptHash = run.ScriptHash,
            ErrorCode = run.ErrorCode,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return new Error(
                "storage.write_failed",
                "The history of synchronizations could not be saved.",
                ErrorCategory.LocalStorage,
                $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    public async Task<Result<IReadOnlyList<MigrationRun>>> ListAsync(ConnectionId? connectionId, int take, CancellationToken cancellationToken)
    {
        var query = db.MigrationRuns.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query
            .OrderByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.MigrationRuns.Where(x => string.Compare(x.StartedAtUtc, cutoff) < 0)
            .ExecuteDeleteAsync(cancellationToken);

        var boundary = await db.MigrationRuns
            .OrderByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id)
            .Skip(maxEntries - 1)
            .Select(x => new { x.StartedAtUtc, x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        var byCount = 0;
        if (boundary is not null)
        {
            var boundaryTime = boundary.StartedAtUtc;
            var boundaryId = boundary.Id;
            byCount = await db.MigrationRuns
                .Where(x => string.Compare(x.StartedAtUtc, boundaryTime) < 0
                    || (x.StartedAtUtc == boundaryTime && string.Compare(x.Id, boundaryId) < 0))
                .ExecuteDeleteAsync(cancellationToken);
        }

        return byAge + byCount;
    }

    private static MigrationRun ToDomain(MigrationRunRecord r) => new(
        Guid.Parse(r.Id),
        r.ConnectionId is null ? null : new ConnectionId(Guid.Parse(r.ConnectionId)),
        DateTimeOffset.ParseExact(
            r.StartedAtUtc, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
        Enum.Parse<MigrationStatus>(r.Status),
        r.StepsTotal,
        r.StepsApplied,
        r.Destructive,
        r.ScriptHash,
        r.ErrorCode);

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
