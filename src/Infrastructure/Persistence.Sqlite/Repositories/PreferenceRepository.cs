using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IPreferenceRepository"/>.</summary>
internal sealed class PreferenceRepository(MdaDbContext db, TimeProvider timeProvider) : IPreferenceRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<string?>> GetAsync(string key, CancellationToken cancellationToken)
    {
        var record = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.Key == key, cancellationToken);
        return Result<string?>.Success(record?.Value);
    }

    public async Task<Result<Unit>> SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        var now = timeProvider.GetUtcNow().UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var existing = await db.Preferences.SingleOrDefaultAsync(x => x.Key == key, cancellationToken);
        if (existing is null)
        {
            db.Preferences.Add(new PreferenceRecord { Key = key, Value = value, UpdatedAtUtc = now });
        }
        else
        {
            existing.Value = value;
            existing.UpdatedAtUtc = now;
        }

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
                "The preference could not be saved.",
                ErrorCategory.LocalStorage,
                $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }
}
