using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Open and save dialogs of the main window; null when the user gives up or there is no window.</summary>
internal static class FilePickers
{
    /// <summary>Asks for one existing file.</summary>
    public static async Task<string?> OpenAsync(params FilePickerFileType[] types)
    {
        if (MainWindow is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <summary>Asks where to save, warning before an existing file is replaced.</summary>
    public static async Task<string?> SaveAsync(string suggestedName, string defaultExtension, params FilePickerFileType[] types)
    {
        if (MainWindow is not { } window)
        {
            return null;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = types,
            ShowOverwritePrompt = true,
        });
        return file?.TryGetLocalPath();
    }

    public static async Task<string?> FolderAsync()
    {
        if (MainWindow is not { } window)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    private static Window? MainWindow =>
        (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
}
