namespace MyDataAdministrator.Presentation.ViewModels.Files;

/// <summary>Dialogs that only choose a path; nothing is read or written.</summary>
public interface IPathPickerService
{
    /// <summary>Where to save a new file; <c>null</c> when the user gives up.</summary>
    Task<string?> PickSaveAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>An existing file; <c>null</c> when the user gives up.</summary>
    Task<string?> PickOpenAsync(CancellationToken cancellationToken);

    /// <summary>An existing folder; <c>null</c> when the user gives up.</summary>
    Task<string?> PickFolderAsync(CancellationToken cancellationToken);
}
