using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IPreferenceRepository"/>.</summary>
internal sealed class PreferenceRepository(MdaDbContext db, TimeProvider timeProvider) : IPreferenceRepository
{
    public async Task<Result<string?>> GetAsync(string key, CancellationToken cancellationToken)
    {
        var record = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.Key == key, cancellationToken);
        return Result<string?>.Success(record?.Value);
    }

    public async Task<Result<Unit>> SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        var now = UtcText.Format(timeProvider.GetUtcNow());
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

        return await db.TrySaveAsync("The preference could not be saved.", cancellationToken);
    }
}
