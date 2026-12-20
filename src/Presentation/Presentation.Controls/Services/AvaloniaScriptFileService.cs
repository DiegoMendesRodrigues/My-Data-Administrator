using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Script file dialogs through the main window's storage provider; reading and writing are in <see cref="ScriptFileStore"/>.</summary>
public sealed class AvaloniaScriptFileService : IScriptFileService
{
    private static readonly FilePickerFileType SqlFiles = new(Strings.EditorSqlFiles) { Patterns = ["*.sql"] };
    private static readonly FilePickerFileType AllFiles = new(Strings.EditorAllFiles) { Patterns = ["*"] };

    /// <inheritdoc />
    public async Task<string?> PickOpenPathAsync(CancellationToken cancellationToken)
    {
        if (Window() is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [SqlFiles, AllFiles],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken)
    {
        if (Window() is not { } window)
        {
            return null;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = "sql",
            FileTypeChoices = [SqlFiles, AllFiles],
            ShowOverwritePrompt = true,
        });

        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public Task<Result<ScriptFileContent>> ReadAsync(string path, CancellationToken cancellationToken) =>
        ScriptFileStore.ReadAsync(path, cancellationToken);

    /// <inheritdoc />
    public Task<Result<Unit>> WriteAsync(string path, string text, ScriptEncoding encoding, CancellationToken cancellationToken) =>
        ScriptFileStore.WriteAsync(path, text, encoding, cancellationToken);

    private static Window? Window() =>
        Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: Window window } ? window : null;
}
