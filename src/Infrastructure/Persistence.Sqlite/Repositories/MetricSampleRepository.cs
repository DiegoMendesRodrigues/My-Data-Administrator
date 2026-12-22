using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IMetricSampleRepository"/>.</summary>
internal sealed class MetricSampleRepository(MdaDbContext db) : IMetricSampleRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<Unit>> AddRangeAsync(ConnectionId connectionId, IReadOnlyList<MetricSample> samples, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var id = connectionId.Value.ToString("D");
        db.MetricSamples.AddRange(samples.Select(s => new MetricSampleRecord
        {
            ConnectionId = id,
            Metric = s.Metric,
            Value = s.Value,
            Granularity = s.Granularity,
            SampledAtUtc = Format(s.SampledAtUtc),
        }));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return new Error("storage.write_failed", "The metrics could not be saved.", ErrorCategory.LocalStorage, $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    public async Task<Result<IReadOnlyList<MetricSample>>> ListAsync(ConnectionId connectionId, DateTimeOffset sinceUtc, int max, CancellationToken cancellationToken)
    {
        var id = connectionId.Value.ToString("D");
        var since = Format(sinceUtc);
        var records = await db.MetricSamples.AsNoTracking()
            .Where(x => x.ConnectionId == id && string.Compare(x.SampledAtUtc, since) >= 0)
            .OrderByDescending(x => x.SampledAtUtc).ThenByDescending(x => x.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

        // Read from the newest one, so the limit drops the oldest samples; returned in time order.
        records.Reverse();
        return records.Select(r => new MetricSample(
            r.Metric, r.Value, r.Granularity,
            DateTimeOffset.ParseExact(r.SampledAtUtc, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal))).ToArray();
    }

    public async Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.MetricSamples.Where(x => string.Compare(x.SampledAtUtc, cutoff) < 0).ExecuteDeleteAsync(cancellationToken);

        var boundary = await db.MetricSamples
            .OrderByDescending(x => x.Id)
            .Skip(maxEntries - 1)
            .Select(x => (long?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var byCount = boundary is { } last ? await db.MetricSamples.Where(x => x.Id < last).ExecuteDeleteAsync(cancellationToken) : 0;
        return byAge + byCount;
    }

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
