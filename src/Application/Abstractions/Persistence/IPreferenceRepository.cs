using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local key-value storage of user preferences. Never stores secrets.</summary>
public interface IPreferenceRepository
{
    /// <summary>Gets a value, or null when the key was never set.</summary>
    Task<Result<string?>> GetAsync(string key, CancellationToken cancellationToken);

    /// <summary>Sets or replaces a value.</summary>
    Task<Result<Unit>> SetAsync(string key, string value, CancellationToken cancellationToken);
}
