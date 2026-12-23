using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The keyboard shortcuts the user changed, by function id; an empty text means "no shortcut".</summary>
public interface IShortcutUseCases
{
    /// <summary>Reads the changes; a damaged value reads as none.</summary>
    Task<Result<IReadOnlyDictionary<string, string>>> GetAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the changes; an empty set restores the defaults.</summary>
    Task<Result<Unit>> SaveAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken);
}
