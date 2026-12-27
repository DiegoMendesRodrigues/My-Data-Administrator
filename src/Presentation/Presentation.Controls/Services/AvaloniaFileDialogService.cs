using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>File dialogs through the main window's storage provider.</summary>
public sealed class AvaloniaFileDialogService : IFileDialogService
{
    /// <inheritdoc />
    public async Task<string?> PickCertificateFileAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: Window window })
        {
            return null;
        }

        var owner = (Avalonia.Application.Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.LastOrDefault(w => w.IsActive) ?? window;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Strings.SslFiles) { Patterns = ["*.pem", "*.crt", "*.cer", "*.key"] }, FilePickerFileTypes.All],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickNewDatabaseFileAsync(string extension)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: Window window })
        {
            return null;
        }

        // The system must not offer to replace: an existing file is refused by the use case.
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "database" + extension,
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = false,
            FileTypeChoices = [new FilePickerFileType(Strings.EditorDatabaseFiles) { Patterns = ["*" + extension] }],
        });
        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickDatabaseFileAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: Window window })
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Strings.EditorDatabaseFiles) { Patterns = ["*.db", "*.sqlite", "*.sqlite3", "*.db3"] },
                new FilePickerFileType(Strings.EditorAllFiles) { Patterns = ["*"] },
            ],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    // Larger than any file of templates the application writes.
    private const int MaxSnippetFileBytes = 2 * 1024 * 1024;

    private static FilePickerFileType SnippetFiles => new(Strings.SnippetFiles) { Patterns = ["*.json"] };

    /// <inheritdoc />
    public async Task<string?> ReadSnippetFileAsync()
    {
        if (ActiveWindow() is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [SnippetFiles] });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return null;
        }

        if (new FileInfo(path).Length > MaxSnippetFileBytes)
        {
            throw new IOException("The file is too large.");
        }

        return await File.ReadAllTextAsync(path);
    }

    /// <inheritdoc />
    public async Task<bool> SaveSnippetFileAsync(string content)
    {
        if (ActiveWindow() is not { } window)
        {
            return false;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "modelos.json",
            DefaultExtension = "json",
            FileTypeChoices = [SnippetFiles],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return false;
        }

        await File.WriteAllTextAsync(path, content);
        return true;
    }

    // The window on top: the templates window is a dialog over the main one.
    private static Window? ActiveWindow() =>
        Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.LastOrDefault(w => w.IsActive) ?? desktop.MainWindow
            : null;

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: Window window })
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }
}
