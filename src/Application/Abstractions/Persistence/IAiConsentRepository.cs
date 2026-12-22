using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>The authorization of one remote provider (RF-MDA-063).</summary>
/// <param name="ProviderId">Provider.</param>
/// <param name="EndpointHash">Hash of kind and address authorized; a change voids it.</param>
/// <param name="GrantedAtUtc">When.</param>
public sealed record AiConsent(Guid ProviderId, string EndpointHash, DateTimeOffset GrantedAtUtc);

/// <summary>Local storage of the authorizations.</summary>
public interface IAiConsentRepository
{
    /// <summary>The authorization of a provider, or null.</summary>
    Task<Result<AiConsent?>> FindAsync(Guid providerId, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces.</summary>
    Task<Result<Unit>> SaveAsync(AiConsent consent, CancellationToken cancellationToken);

    /// <summary>Forgets every authorization.</summary>
    Task<Result<Unit>> ClearAsync(CancellationToken cancellationToken);
}
