using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads and saves the look of the window (theme and visible bars); kept in the local preferences.</summary>
public interface IAppearanceUseCases
{
    /// <summary>Gets the settings; anything missing or invalid is the default.</summary>
    Task<Result<AppearanceSettingsDto>> GetAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings; an unknown theme is refused.</summary>
    Task<Result<Unit>> SaveAsync(AppearanceSettingsDto settings, CancellationToken cancellationToken);

    /// <summary>The connections the user chose not to show in the panel.</summary>
    Task<Result<IReadOnlyList<Guid>>> GetHiddenConnectionsAsync(CancellationToken cancellationToken);

    /// <summary>Saves the connections that are not shown in the panel.</summary>
    Task<Result<Unit>> SaveHiddenConnectionsAsync(IReadOnlyList<Guid> connectionIds, CancellationToken cancellationToken);
}
