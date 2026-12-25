using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The catalog folders of an open session (ADR-MDA-071).</summary>
public interface ICatalogUseCases
{
    /// <summary>The folders of the connector of the session; empty when it has none.</summary>
    IReadOnlyList<CatalogFolder> Folders(Guid sessionId);

    /// <summary>Reads a folder.</summary>
    Task<Result<CatalogListing>> ListAsync(Guid sessionId, CatalogFolderKind folder, CancellationToken cancellationToken);

    /// <summary>The definition of an object, or <c>null</c>.</summary>
    Task<Result<string?>> GetDefinitionAsync(Guid sessionId, CatalogFolderKind folder, string itemKey, CancellationToken cancellationToken);

    /// <summary>The script, its target and the token to confirm it.</summary>
    Task<Result<CatalogPreviewDto>> PreviewAsync(CatalogActionRequest request, CancellationToken cancellationToken);

    /// <summary>Runs the confirmed action.</summary>
    Task<Result<CatalogResultDto>> ExecuteAsync(CatalogActionRequest request, CancellationToken cancellationToken);
}
