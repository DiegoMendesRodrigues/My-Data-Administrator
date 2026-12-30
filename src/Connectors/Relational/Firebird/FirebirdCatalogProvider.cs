using System.Globalization;
using FirebirdSql.Data.FirebirdClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>
/// The Firebird catalog: the shared relational folders, plus the creation of a database through the driver (ADR-MDA-092). The
/// server never overwrites an existing file (<c>overwrite: false</c>), and its <c>DatabaseAccess</c> setting limits the paths.
/// </summary>
internal sealed class FirebirdCatalogProvider(FirebirdConnectionFactory factory, RelationalCatalogProvider folders) : ICatalogProvider
{
    public IReadOnlyList<CatalogFolder> Folders => folders.Folders;

    public Task<Result<CatalogListing>> ListAsync(IDatabaseSession session, CatalogFolderKind folder, CancellationToken cancellationToken) =>
        folders.ListAsync(session, folder, cancellationToken);

    public Task<Result<string?>> GetDefinitionAsync(IDatabaseSession session, CatalogFolderKind folder, CatalogItem item, CancellationToken cancellationToken) =>
        folders.GetDefinitionAsync(session, folder, item, cancellationToken);

    public Result<CatalogScript> BuildAction(CatalogFolderKind folder, CatalogActionKind action, CatalogItem? item, IReadOnlyDictionary<string, string> values) =>
        folders.BuildAction(folder, action, item, values);

    public bool RunsThroughDriver(CatalogFolderKind folder, CatalogActionKind action) =>
        folder == CatalogFolderKind.Databases && action == CatalogActionKind.Create;

    public async Task<Result<Unit>> RunThroughDriverAsync(
        ConnectionOptions options,
        CatalogFolderKind folder,
        CatalogActionKind action,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(values);

        // The values are checked again here: nothing that did not pass the form rules reaches the driver.
        if (!RunsThroughDriver(folder, action))
        {
            return Error.Unsupported("catalog.action_unsupported", "This action is not available here.");
        }

        var checkedScript = folders.BuildAction(folder, action, null, values);
        if (checkedScript.IsFailure)
        {
            return checkedScript.Error!;
        }

        var builder = factory.BuildConnectionString(options with { DatabaseOrCatalog = values["path"].Trim() });
        if (builder.IsFailure)
        {
            return builder.Error!;
        }

        try
        {
            await FbConnection.CreateDatabaseAsync(
                builder.Value.ConnectionString, int.Parse(values["page_size"], CultureInfo.InvariantCulture), forcedWrites: true, overwrite: false, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (FbException ex)
        {
            return new Error("firebird.create_database_failed", ex.Message, ErrorCategory.Dependency);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<Unit>.Cancelled();
        }
    }
}
