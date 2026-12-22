using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>A provider as stored. The key itself lives only in the secret store.</summary>
/// <param name="Id">Id.</param>
/// <param name="Kind">Kind.</param>
/// <param name="DisplayName">Name.</param>
/// <param name="Endpoint">Base address.</param>
/// <param name="Model">Model.</param>
/// <param name="IsRemote">Whether what is sent leaves this computer.</param>
/// <param name="Secret">Reference to the key.</param>
/// <param name="CreatedAtUtc">Creation.</param>
/// <param name="UpdatedAtUtc">Last change.</param>
public sealed record StoredAiProvider(
    Guid Id, string Kind, string DisplayName, string Endpoint, string Model, bool IsRemote, SecretReference? Secret,
    DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

/// <summary>Local storage of the configured AI providers.</summary>
public interface IAiProviderRepository
{
    /// <summary>All providers, by name.</summary>
    Task<Result<IReadOnlyList<StoredAiProvider>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>One provider, or null.</summary>
    Task<Result<StoredAiProvider?>> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces.</summary>
    Task<Result<Unit>> SaveAsync(StoredAiProvider provider, CancellationToken cancellationToken);

    /// <summary>Deletes; deleting a missing one succeeds.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
