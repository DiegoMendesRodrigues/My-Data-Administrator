using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IAuditRepository"/>.</summary>
internal sealed class AuditRepository(MdaDbContext db) : IAuditRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<Unit>> AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = auditEvent.Id.ToString("D"),
            ConnectionId = auditEvent.ConnectionId?.Value.ToString("D"),
            Operation = auditEvent.Operation,
            Target = auditEvent.Target,
            Outcome = auditEvent.Outcome.ToString(),
            OccurredAtUtc = Format(auditEvent.OccurredAtUtc),
            CorrelationId = auditEvent.CorrelationId.ToString("D"),
            DetailsJson = auditEvent.DetailsJson,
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
                "The audit trail could not be saved.",
                ErrorCategory.LocalStorage,
                $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    public async Task<Result<IReadOnlyList<AuditEvent>>> ListAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var records = await db.AuditEvents.AsNoTracking()
            .OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<IReadOnlyList<AuditEvent>>> ListAsync(
        ConnectionId? connectionId, AuditOutcome? outcome, string? operationPrefix, int skip, int take, CancellationToken cancellationToken)
    {
        var query = db.AuditEvents.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        if (outcome is { } o)
        {
            var name = o.ToString();
            query = query.Where(x => x.Outcome == name);
        }

        if (!string.IsNullOrEmpty(operationPrefix))
        {
            query = query.Where(x => x.Operation.StartsWith(operationPrefix));
        }

        var records = await query
            .OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken)
    {
        var query = db.AuditEvents.AsQueryable();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        return await query.ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.AuditEvents.Where(x => string.Compare(x.OccurredAtUtc, cutoff) < 0)
            .ExecuteDeleteAsync(cancellationToken);

        // The last event to keep is the maxEntries-th newest; everything older goes in one range delete.
        var boundary = await db.AuditEvents
            .OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip(maxEntries - 1)
            .Select(x => new { x.OccurredAtUtc, x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        var byCount = 0;
        if (boundary is not null)
        {
            var boundaryTime = boundary.OccurredAtUtc;
            var boundaryId = boundary.Id;
            byCount = await db.AuditEvents
                .Where(x => string.Compare(x.OccurredAtUtc, boundaryTime) < 0
                    || (x.OccurredAtUtc == boundaryTime && string.Compare(x.Id, boundaryId) < 0))
                .ExecuteDeleteAsync(cancellationToken);
        }

        return byAge + byCount;
    }

    private static AuditEvent ToDomain(AuditEventRecord r) => new(
        Guid.Parse(r.Id),
        r.ConnectionId is null ? null : new ConnectionId(Guid.Parse(r.ConnectionId)),
        r.Operation,
        r.Target,
        Enum.Parse<AuditOutcome>(r.Outcome),
        DateTimeOffset.ParseExact(
            r.OccurredAtUtc, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
        Guid.Parse(r.CorrelationId),
        r.DetailsJson);

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
