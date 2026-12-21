using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Presentation.ViewModels.Files;

/// <summary>File dialogs and text access for model files (<c>*.mdamodel.json</c>, ADR-MDA-025).</summary>
public interface IModelFileService
{
    /// <summary>Asks for a model file to open; <c>null</c> when the user cancels.</summary>
    Task<string?> PickOpenPathAsync(CancellationToken cancellationToken);

    /// <summary>Asks where to save a model; <c>null</c> when the user cancels.</summary>
    Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>Reads the text of a model file (UTF-8, at most 64 MiB).</summary>
    Task<Result<string>> ReadAsync(string path, CancellationToken cancellationToken);

    /// <summary>Asks where to save the diagram as <paramref name="extension"/> (<c>png</c>, <c>svg</c> or <c>pdf</c>); <c>null</c> when the user cancels.</summary>
    Task<string?> PickDiagramSavePathAsync(string suggestedName, string extension, CancellationToken cancellationToken);

    /// <summary>Writes binary content (a PNG or a PDF) through a temporary file, so a failure never leaves a partial file.</summary>
    Task<Result<Unit>> WriteBytesAsync(string path, byte[] content, CancellationToken cancellationToken);

    /// <summary>Writes the text of a model file (UTF-8 without BOM) through a temporary file, so a failure never leaves a partial file.</summary>
    Task<Result<Unit>> WriteAsync(string path, string text, CancellationToken cancellationToken);
}

/// <summary>Draws the ER diagram as a PNG (implemented over the screen painter in <c>Presentation.Controls</c>, ADR-MDA-005).</summary>
public interface IDiagramImageRenderer
{
    /// <summary>The diagram as PNG bytes.</summary>
    byte[] RenderPng(ErDiagramModel diagram);
}
