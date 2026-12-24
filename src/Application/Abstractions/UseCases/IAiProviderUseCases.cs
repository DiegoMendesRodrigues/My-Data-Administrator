using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Configuration of the AI providers (RF-MDA-062, ADR-MDA-048).</summary>
public interface IAiProviderUseCases
{
    /// <summary>Preferences.</summary>
    Task<Result<AiSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Saves the preferences. Turning AI off also forgets every consent.</summary>
    Task<Result<Unit>> SaveSettingsAsync(AiSettingsDto settings, CancellationToken cancellationToken);

    /// <summary>Configured providers.</summary>
    Task<Result<IReadOnlyList<AiProviderDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Which kinds of local provider are on this computer. Works with AI off: nothing is sent.</summary>
    Task<Result<IReadOnlyDictionary<string, bool>>> DetectLocalAsync(CancellationToken cancellationToken);

    /// <summary>Creates or changes a provider.</summary>
    Task<Result<AiProviderDto>> SaveAsync(SaveAiProviderRequest request, CancellationToken cancellationToken);

    /// <summary>Removes a provider and its key.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The models of a local server, before the provider is saved. Refuses remote kinds and addresses of other computers.
    /// Needs AI turned on.
    /// </summary>
    Task<Result<IReadOnlyList<string>>> ListLocalModelsAsync(string kind, string endpoint, CancellationToken cancellationToken);

    /// <summary>Asks the server for its models, which also tests the connection. Needs AI turned on.</summary>
    Task<Result<IReadOnlyList<string>>> ListModelsAsync(Guid id, CancellationToken cancellationToken);
}
