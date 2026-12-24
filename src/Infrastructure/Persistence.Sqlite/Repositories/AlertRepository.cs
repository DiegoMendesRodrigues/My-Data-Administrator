using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IAlertRepository"/>.</summary>
internal sealed class AlertRepository(MdaDbContext db) : IAlertRepository
{
    public async Task<Result<IReadOnlyList<AlertRule>>> ListRulesAsync(ConnectionId? connectionId, CancellationToken cancellationToken)
    {
        var query = db.AlertRules.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query.OrderBy(x => x.CreatedAtUtc).ToListAsync(cancellationToken);
        return records.Select(r => new AlertRule(
            Guid.Parse(r.Id), new ConnectionId(Guid.Parse(r.ConnectionId)), r.Metric, r.Comparator, r.Threshold, r.WindowSeconds,
            r.Enabled, r.Firing, r.SilencedUntilUtc is null ? null : UtcText.Parse(r.SilencedUntilUtc), UtcText.Parse(r.CreatedAtUtc), r.Dismissed)).ToArray();
    }

    public async Task<Result<Unit>> AddRuleAsync(AlertRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        db.AlertRules.Add(new AlertRuleRecord
        {
            Id = rule.Id.ToString("D"),
            ConnectionId = rule.ConnectionId.Value.ToString("D"),
            Metric = rule.Metric,
            Comparator = rule.Comparator,
            Threshold = rule.Threshold,
            WindowSeconds = rule.WindowSeconds,
            Enabled = rule.Enabled,
            Firing = rule.Firing,
            Dismissed = rule.Dismissed,
            SilencedUntilUtc = rule.SilencedUntilUtc is { } until ? UtcText.Format(until) : null,
            CreatedAtUtc = UtcText.Format(rule.CreatedAtUtc),
        });
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> UpdateRuleAsync(AlertRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var id = rule.Id.ToString("D");
        var record = await db.AlertRules.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            return Error.NotFound("alert.not_found", "The rule does not exist.");
        }

        record.Enabled = rule.Enabled;
        record.Firing = rule.Firing;
        record.Dismissed = rule.Dismissed;
        record.SilencedUntilUtc = rule.SilencedUntilUtc is { } until ? UtcText.Format(until) : null;
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> DeleteRuleAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        var removed = await db.AlertRules.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return removed == 0 ? Error.NotFound("alert.not_found", "The rule does not exist.") : Result.Success();
    }

    public async Task<Result<Unit>> AddEventAsync(AlertEvent alertEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alertEvent);
        db.AlertEvents.Add(new AlertEventRecord
        {
            RuleId = alertEvent.RuleId.ToString("D"),
            ConnectionId = alertEvent.ConnectionId.Value.ToString("D"),
            Metric = alertEvent.Metric,
            State = alertEvent.State,
            Value = alertEvent.Value,
            AtUtc = UtcText.Format(alertEvent.AtUtc),
        });
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<IReadOnlyList<AlertEvent>>> ListEventsAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken)
    {
        var query = db.AlertEvents.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query.OrderByDescending(x => x.AtUtc).ThenByDescending(x => x.Id).Take(max).ToListAsync(cancellationToken);
        return records.Select(r => new AlertEvent(
            r.Id, Guid.Parse(r.RuleId), new ConnectionId(Guid.Parse(r.ConnectionId)), r.Metric, r.State, r.Value, UtcText.Parse(r.AtUtc))).ToArray();
    }

    public async Task<Result<int>> CountFiringAsync(CancellationToken cancellationToken) =>
        await db.AlertRules.CountAsync(x => x.Enabled && x.Firing && !x.Dismissed, cancellationToken);

    public async Task<Result<int>> PurgeEventsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = UtcText.Format(olderThanUtc);
        var byAge = await db.AlertEvents.Where(x => string.Compare(x.AtUtc, cutoff) < 0).ExecuteDeleteAsync(cancellationToken);
        var boundary = await db.AlertEvents.OrderByDescending(x => x.Id).Skip(maxEntries - 1).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
        var byCount = boundary is { } last ? await db.AlertEvents.Where(x => x.Id < last).ExecuteDeleteAsync(cancellationToken) : 0;
        return byAge + byCount;
    }

    private async Task<Result<Unit>> SaveAsync(CancellationToken cancellationToken)
    {
        return await db.TrySaveAsync("The alert data could not be saved.", cancellationToken, Error.NotFound("connection.not_found", "The connection does not exist."));
    }
}
