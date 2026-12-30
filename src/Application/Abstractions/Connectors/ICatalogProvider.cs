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

    /// <summary>
    /// Whether the action cannot run as a statement on an open connection and goes through the driver (the <c>CREATE DATABASE</c>
    /// of Firebird, ADR-MDA-092). The script of <see cref="BuildAction"/> is still what is shown, confirmed and audited by hash.
    /// </summary>
    bool RunsThroughDriver(CatalogFolderKind folder, CatalogActionKind action) => false;

    /// <summary>Runs an action for which <see cref="RunsThroughDriver"/> is true, with the settings of the session's connection.</summary>
    Task<Result<Unit>> RunThroughDriverAsync(
        ConnectionOptions options,
        CatalogFolderKind folder,
        CatalogActionKind action,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<Unit>>(Error.Unsupported("catalog.action_unsupported", "This action is not available here."));
}
