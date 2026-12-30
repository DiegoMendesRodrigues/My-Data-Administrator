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
    public Task<string?> PickOpenPathAsync(CancellationToken cancellationToken) => FilePickers.OpenAsync(SqlFiles, AllFiles);

    /// <inheritdoc />
    public Task<string?> PickValueFileAsync(CancellationToken cancellationToken) => FilePickers.OpenAsync(AllFiles);

    /// <inheritdoc />
    public Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken) =>
        FilePickers.SaveAsync(suggestedName, "sql", SqlFiles, AllFiles);

    /// <inheritdoc />
    public async Task<ExportFileChoice?> PickExportFileAsync(string suggestedName, CancellationToken cancellationToken)
    {
        var types = new (ExportFormat Format, FilePickerFileType Type, string Extension)[]
        {
            (ExportFormat.Csv, new FilePickerFileType(Strings.ExportFilterCsv) { Patterns = ["*.csv"] }, ".csv"),
            (ExportFormat.Tsv, new FilePickerFileType(Strings.ExportFilterTsv) { Patterns = ["*.tsv"] }, ".tsv"),
            (ExportFormat.Json, new FilePickerFileType(Strings.ExportFilterJson) { Patterns = ["*.json"] }, ".json"),
            (ExportFormat.JsonLines, new FilePickerFileType(Strings.ExportFilterJsonLines) { Patterns = ["*.jsonl"] }, ".jsonl"),
            (ExportFormat.Xlsx, new FilePickerFileType(Strings.ExportFilterXlsx) { Patterns = ["*.xlsx"] }, ".xlsx"),
            (ExportFormat.Insert, new FilePickerFileType(Strings.ExportFilterInsert) { Patterns = ["*.sql"] }, ".sql"),
        };
        if (await FilePickers.SaveAsync(suggestedName, "csv", [.. types.Select(t => t.Type)]) is not { } path)
        {
            return null;
        }

        // The format is the file type the user chose, or else what the extension says; CSV when neither does.
        var extension = Path.GetExtension(path);
        var match = types.FirstOrDefault(t => string.Equals(t.Extension, extension, StringComparison.OrdinalIgnoreCase));
        return new ExportFileChoice(path, match.Type is null ? ExportFormat.Csv : match.Format);
    }

    /// <inheritdoc />
    public Task<string?> PickReportFileAsync(string suggestedName, string extension, CancellationToken cancellationToken) =>
        FilePickers.SaveAsync(suggestedName, extension, [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = ["*." + extension] }]);

    /// <inheritdoc />
    public Task<string?> PickImportFileAsync(CancellationToken cancellationToken) =>
        FilePickers.OpenAsync(
            new FilePickerFileType(Strings.ImportFilterAll) { Patterns = ["*.csv", "*.tsv", "*.json", "*.jsonl", "*.ndjson", "*.xlsx"] },
            AllFiles);

    /// <inheritdoc />
    public Task<Result<ScriptFileContent>> ReadAsync(string path, CancellationToken cancellationToken) =>
        ScriptFileStore.ReadAsync(path, cancellationToken);

    /// <inheritdoc />
    public Task<Result<Unit>> WriteAsync(string path, string text, ScriptEncoding encoding, CancellationToken cancellationToken) =>
        ScriptFileStore.WriteAsync(path, text, encoding, cancellationToken);
}
