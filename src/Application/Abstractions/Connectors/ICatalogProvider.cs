using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// The server's own catalog beyond schemas and tables (ADR-MDA-071): databases, extensions, publications, tablespaces, jobs,
/// system information. A connector without it returns <c>null</c> from <see cref="IDatabaseConnector.Catalog"/>.
/// </summary>
public interface ICatalogProvider
{
    /// <summary>The folders the connector reads, in the order the explorer shows them.</summary>
    IReadOnlyList<CatalogFolder> Folders { get; }

    /// <summary>Reads the objects of a folder. A server that refuses the read gives a failure, never an empty list.</summary>
    Task<Result<CatalogListing>> ListAsync(IDatabaseSession session, CatalogFolderKind folder, CancellationToken cancellationToken);

    /// <summary>The definition (DDL) of an object, or <c>null</c> when the server gives none. It never carries a password.</summary>
    Task<Result<string?>> GetDefinitionAsync(IDatabaseSession session, CatalogFolderKind folder, CatalogItem item, CancellationToken cancellationToken);

    /// <summary>
    /// The script of an action. Values are checked against the parameters of the action and quoted by the dialect; the display
    /// text masks every secret.
    /// </summary>
    Result<CatalogScript> BuildAction(CatalogFolderKind folder, CatalogActionKind action, CatalogItem? item, IReadOnlyDictionary<string, string> values);
}
