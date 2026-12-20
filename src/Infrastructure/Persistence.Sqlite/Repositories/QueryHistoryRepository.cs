using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IQueryHistoryRepository"/>.</summary>
internal sealed class QueryHistoryRepository(MdaDbContext db) : IQueryHistoryRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<Unit>> AddAsync(QueryHistoryEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        db.QueryHistory.Add(ToRecord(entry));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return WriteFailed(sqlite);
        }
    }

    public async Task<Result<IReadOnlyList<QueryHistoryEntry>>> ListAsync(
        ConnectionId? connectionId, int skip, int take, CancellationToken cancellationToken)
    {
        var query = db.QueryHistory.AsNoTracking();
        if (connectionId is { } id)
        {
            var key = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == key);
        }

        var records = await query
            .OrderByDescending(x => x.ExecutedAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        var removed = await db.QueryHistory.Where(x => x.Id == key).ExecuteDeleteAsync(cancellationToken);
        return removed == 0
            ? Error.NotFound("history.entry_not_found", "The history entry does not exist.")
            : Result.Success();
    }

    public async Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken)
    {
        var query = db.QueryHistory.AsQueryable();
        if (connectionId is { } id)
        {
            var key = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == key);
        }

        return await query.ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<Result<int>> PurgeAsync(
        DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.QueryHistory.Where(x => string.Compare(x.ExecutedAtUtc, cutoff) < 0)
            .ExecuteDeleteAsync(cancellationToken);

        // The last entry to keep is the maxEntries-th newest one; everything older goes in a single range
        // delete. (A NOT IN over a LIMIT subquery took more than 20 s for 100 thousand rows on the CI.)
        var boundary = await db.QueryHistory
            .OrderByDescending(x => x.ExecutedAtUtc).ThenByDescending(x => x.Id)
            .Skip(maxEntries - 1)
            .Select(x => new { x.ExecutedAtUtc, x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        var byCount = 0;
        if (boundary is not null)
        {
            var boundaryTime = boundary.ExecutedAtUtc;
            var boundaryId = boundary.Id;
            byCount = await db.QueryHistory
                .Where(x => string.Compare(x.ExecutedAtUtc, boundaryTime) < 0
                    || (x.ExecutedAtUtc == boundaryTime && string.Compare(x.Id, boundaryId) < 0))
                .ExecuteDeleteAsync(cancellationToken);
        }

        return byAge + byCount;
    }

    private static Error WriteFailed(SqliteException sqlite) => new(
        "storage.write_failed",
        "The SQL history could not be saved.",
        ErrorCategory.LocalStorage,
        $"SQLite error {sqlite.SqliteErrorCode}");

    private static QueryHistoryRecord ToRecord(QueryHistoryEntry e) => new()
    {
        Id = e.Id.ToString("D"),
        ConnectionId = e.ConnectionId?.Value.ToString("D"),
        ConnectorId = e.ConnectorId,
        SqlText = e.SqlText,
        SqlHash = e.SqlHash,
        TextTruncated = e.TextTruncated,
        StatementCount = e.StatementCount,
        Outcome = e.Outcome.ToString(),
        DurationMilliseconds = e.DurationMilliseconds,
        RowsAffected = e.RowsAffected,
        ErrorCode = e.ErrorCode,
        ExecutedAtUtc = Format(e.ExecutedAtUtc),
    };

    private static QueryHistoryEntry ToDomain(QueryHistoryRecord r) => new(
        Guid.Parse(r.Id),
        r.ConnectionId is null ? null : new ConnectionId(Guid.Parse(r.ConnectionId)),
        r.ConnectorId,
        r.SqlText,
        r.SqlHash,
        r.TextTruncated,
        r.StatementCount,
        Enum.Parse<QueryOutcome>(r.Outcome),
        r.DurationMilliseconds,
        r.RowsAffected,
        r.ErrorCode,
        DateTimeOffset.ParseExact(
            r.ExecutedAtUtc, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal));

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
