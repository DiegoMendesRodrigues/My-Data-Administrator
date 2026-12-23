namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>File dialogs, implemented by the view layer.</summary>
public interface IFileDialogService
{
    /// <summary>Lets the user pick an existing database file. Returns null when cancelled.</summary>
    Task<string?> PickDatabaseFileAsync();

    /// <summary>Chooses a certificate or private key file; null when cancelled.</summary>
    Task<string?> PickCertificateFileAsync();

    /// <summary>Lets the user pick a folder. Returns null when cancelled.</summary>
    Task<string?> PickFolderAsync();
}
