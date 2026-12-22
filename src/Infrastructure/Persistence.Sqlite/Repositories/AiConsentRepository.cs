using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IAiConsentRepository"/>.</summary>
internal sealed class AiConsentRepository(MdaDbContext db) : IAiConsentRepository
{
    public async Task<Result<AiConsent?>> FindAsync(Guid providerId, CancellationToken cancellationToken)
    {
        var key = providerId.ToString("D");
        var record = await db.AiConsents.AsNoTracking().SingleOrDefaultAsync(x => x.ProviderId == key, cancellationToken);
        return Result<AiConsent?>.Success(record is null ? null : new AiConsent(
            providerId,
            record.EndpointHash,
            UtcText.Parse(record.GrantedAtUtc)));
    }

    public async Task<Result<Unit>> SaveAsync(AiConsent consent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var key = consent.ProviderId.ToString("D");
        var record = await db.AiConsents.SingleOrDefaultAsync(x => x.ProviderId == key, cancellationToken);
        if (record is null)
        {
            record = new AiConsentRecord { ProviderId = key };
            db.AiConsents.Add(record);
        }

        record.EndpointHash = consent.EndpointHash;
        record.GrantedAtUtc = UtcText.Format(consent.GrantedAtUtc);
        return await db.TrySaveAsync("The authorization could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> ClearAsync(CancellationToken cancellationToken)
    {
        await db.AiConsents.ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }
}
