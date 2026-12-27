namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>File dialogs, implemented by the view layer.</summary>
public interface IFileDialogService
{
    /// <summary>Lets the user pick an existing database file. Returns null when cancelled.</summary>
    Task<string?> PickDatabaseFileAsync();

    /// <summary>Lets the user choose where to create a database file; null when cancelled.</summary>
    Task<string?> PickNewDatabaseFileAsync(string extension) => Task.FromResult<string?>(null);

    /// <summary>Chooses a certificate or private key file; null when cancelled.</summary>
    Task<string?> PickCertificateFileAsync();

    /// <summary>Lets the user pick a folder. Returns null when cancelled.</summary>
    Task<string?> PickFolderAsync();

    /// <summary>Lets the user choose a file of code templates and reads it; <c>null</c> when cancelled.</summary>
    Task<string?> ReadSnippetFileAsync() => Task.FromResult<string?>(null);

    /// <summary>Lets the user choose where to write the file of code templates; <c>false</c> when cancelled.</summary>
    Task<bool> SaveSnippetFileAsync(string content) => Task.FromResult(false);
}
