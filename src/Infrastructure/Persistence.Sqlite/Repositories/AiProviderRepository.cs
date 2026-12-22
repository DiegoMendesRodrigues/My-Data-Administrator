using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IAiProviderRepository"/>.</summary>
internal sealed class AiProviderRepository(MdaDbContext db) : IAiProviderRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<IReadOnlyList<StoredAiProvider>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.AiProviders.AsNoTracking().OrderBy(x => x.DisplayName).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        return records.Select(ToStored).ToArray();
    }

    public async Task<Result<StoredAiProvider?>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        var record = await db.AiProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, cancellationToken);
        return Result<StoredAiProvider?>.Success(record is null ? null : ToStored(record));
    }

    public async Task<Result<Unit>> SaveAsync(StoredAiProvider provider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var key = provider.Id.ToString("D");
        var record = await db.AiProviders.SingleOrDefaultAsync(x => x.Id == key, cancellationToken);
        if (record is null)
        {
            record = new AiProviderRecord { Id = key };
            db.AiProviders.Add(record);
        }

        record.Kind = provider.Kind;
        record.DisplayName = provider.DisplayName;
        record.Endpoint = provider.Endpoint;
        record.Model = provider.Model;
        record.IsRemote = provider.IsRemote;
        record.SecretProvider = provider.Secret?.Provider;
        record.SecretKey = provider.Secret?.Key;
        record.CreatedAtUtc = Format(provider.CreatedAtUtc);
        record.UpdatedAtUtc = Format(provider.UpdatedAtUtc);
        return await CommitAsync(cancellationToken);
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        var record = await db.AiProviders.SingleOrDefaultAsync(x => x.Id == key, cancellationToken);
        if (record is null)
        {
            return Result.Success();
        }

        db.AiProviders.Remove(record);
        return await CommitAsync(cancellationToken);
    }

    private async Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return new Error("storage.write_failed", "The AI provider could not be saved.", ErrorCategory.LocalStorage, $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    private static StoredAiProvider ToStored(AiProviderRecord r) => new(
        Guid.Parse(r.Id), r.Kind, r.DisplayName, r.Endpoint, r.Model, r.IsRemote,
        r.SecretProvider is { } provider && r.SecretKey is { } key ? new SecretReference(provider, key) : null,
        Parse(r.CreatedAtUtc), Parse(r.UpdatedAtUtc));

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.ParseExact(value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
