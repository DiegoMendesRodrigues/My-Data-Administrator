using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using MyDataAdministrator.Application.Contracts.Export;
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
    public async Task<ExportFileChoice?> PickExportFileAsync(string suggestedName, CancellationToken cancellationToken)
    {
        if (Window() is not { } window)
        {
            return null;
        }

        var types = new (ExportFormat Format, FilePickerFileType Type, string Extension)[]
        {
            (ExportFormat.Csv, new FilePickerFileType(Strings.ExportFilterCsv) { Patterns = ["*.csv"] }, ".csv"),
            (ExportFormat.Tsv, new FilePickerFileType(Strings.ExportFilterTsv) { Patterns = ["*.tsv"] }, ".tsv"),
            (ExportFormat.Json, new FilePickerFileType(Strings.ExportFilterJson) { Patterns = ["*.json"] }, ".json"),
            (ExportFormat.JsonLines, new FilePickerFileType(Strings.ExportFilterJsonLines) { Patterns = ["*.jsonl"] }, ".jsonl"),
            (ExportFormat.Xlsx, new FilePickerFileType(Strings.ExportFilterXlsx) { Patterns = ["*.xlsx"] }, ".xlsx"),
            (ExportFormat.Insert, new FilePickerFileType(Strings.ExportFilterInsert) { Patterns = ["*.sql"] }, ".sql"),
        };
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [.. types.Select(t => t.Type)],
            ShowOverwritePrompt = true,
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return null;
        }

        // The format is the file type the user chose, or else what the extension says; CSV when neither does.
        var extension = Path.GetExtension(path);
        var match = types.FirstOrDefault(t => string.Equals(t.Extension, extension, StringComparison.OrdinalIgnoreCase));
        return new ExportFileChoice(path, match.Type is null ? ExportFormat.Csv : match.Format);
    }

    /// <inheritdoc />
    public async Task<string?> PickImportFileAsync(CancellationToken cancellationToken)
    {
        if (Window() is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Strings.ImportFilterAll) { Patterns = ["*.csv", "*.tsv", "*.json", "*.jsonl", "*.ndjson", "*.xlsx"] },
                AllFiles,
            ],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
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
