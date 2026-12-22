using System.Text;
using Avalonia.Platform.Storage;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Model file dialogs through the main window's storage provider, and UTF-8 text access.</summary>
public sealed class AvaloniaModelFileService : IModelFileService
{
    private const long MaxBytes = 64L * 1024 * 1024;

    private static readonly FilePickerFileType ModelFiles = new(Strings.ModelFileType) { Patterns = ["*.mdamodel.json"] };

    /// <inheritdoc />
    public Task<string?> PickOpenPathAsync(CancellationToken cancellationToken) => FilePickers.OpenAsync(ModelFiles);

    /// <inheritdoc />
    public Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken) =>
        FilePickers.SaveAsync(suggestedName, "mdamodel.json", ModelFiles);

    /// <inheritdoc />
    public Task<string?> PickDiagramSavePathAsync(string suggestedName, string extension, CancellationToken cancellationToken) =>
        FilePickers.SaveAsync(suggestedName, extension, new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = ["*." + extension] });

    /// <inheritdoc />
    public async Task<Result<Unit>> WriteBytesAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".", $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.Validation("model.file_unwritable", "The file could not be saved: " + ex.Message);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <inheritdoc />
    public async Task<Result<string>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            if (new FileInfo(path).Length > MaxBytes)
            {
                return Error.Validation("model.file_too_large", "The model file is larger than 64 MiB.");
            }

            return await File.ReadAllTextAsync(path, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.Validation("model.file_unreadable", "The model file could not be read: " + ex.Message);
        }
    }

    /// <inheritdoc />
    public Task<Result<Unit>> WriteAsync(string path, string text, CancellationToken cancellationToken) =>
        WriteBytesAsync(path, new UTF8Encoding(false).GetBytes(text), cancellationToken);
}
