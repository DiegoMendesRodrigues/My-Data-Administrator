using Avalonia.Platform.Storage;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Path dialogs through the main window's storage provider.</summary>
public sealed class AvaloniaPathPickerService : IPathPickerService
{
    private static readonly FilePickerFileType AllFiles = new(Strings.EditorAllFiles) { Patterns = ["*"] };

    /// <inheritdoc />
    public Task<string?> PickSaveAsync(string suggestedName, CancellationToken cancellationToken) =>
        FilePickers.SaveAsync(suggestedName, Path.GetExtension(suggestedName).TrimStart('.'), AllFiles);

    /// <inheritdoc />
    public Task<string?> PickOpenAsync(CancellationToken cancellationToken) => FilePickers.OpenAsync(AllFiles);

    /// <inheritdoc />
    public Task<string?> PickFolderAsync(CancellationToken cancellationToken) => FilePickers.FolderAsync();
}
