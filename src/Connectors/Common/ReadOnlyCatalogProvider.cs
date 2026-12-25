using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>A folder of a read-only catalog and how its objects are read.</summary>
/// <param name="Kind">Which folder.</param>
/// <param name="Group">Where it sits.</param>
/// <param name="ReadAsync">Reads the objects with the connector's client; failures may be thrown.</param>
public sealed record ReadOnlyCatalogFolder(
    CatalogFolderKind Kind,
    CatalogGroup Group,
    Func<IDatabaseSession, CancellationToken, Task<Result<IReadOnlyList<CatalogItem>>>> ReadAsync);

/// <summary>Catalog folders of a connector that never writes: lists and properties only (ADR-MDA-071).</summary>
public sealed class ReadOnlyCatalogProvider : ICatalogProvider
{
    /// <summary>Objects read from one folder; a longer list is cut and marked.</summary>
    public const int MaxItems = 6000;

    private readonly IReadOnlyList<ReadOnlyCatalogFolder> _folders;
    private readonly Func<Exception, bool, Error> _error;

    /// <summary>Creates the provider with the folders and the mapping of the driver's exceptions.</summary>
    public ReadOnlyCatalogProvider(Func<Exception, bool, Error> error, params ReadOnlyCatalogFolder[] folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        _error = error;
        _folders = folders;
        Folders = [.. folders.Select(f => new CatalogFolder(f.Kind, f.Group, []))];
    }

    /// <inheritdoc />
    public IReadOnlyList<CatalogFolder> Folders { get; }

    /// <summary>An item from column and value pairs, see <see cref="CatalogItem.FromColumns"/>.</summary>
    public static CatalogItem Item(params (string Column, object? Value)[] columns) => CatalogItem.FromColumns(columns);

    /// <inheritdoc />
    public async Task<Result<CatalogListing>> ListAsync(IDatabaseSession session, CatalogFolderKind folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_folders.FirstOrDefault(f => f.Kind == folder) is not { } found)
        {
            return Error.Unsupported("catalog.unsupported", "This connector does not have this folder.");
        }

        try
        {
            var read = await found.ReadAsync(session, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
            {
                return read.IsCancelled ? Result<CatalogListing>.Cancelled() : read.Error!;
            }

            return new CatalogListing([.. read.Value.Take(MaxItems)], read.Value.Count > MaxItems);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return cancellationToken.IsCancellationRequested ? Result<CatalogListing>.Cancelled() : _error(ex, false);
        }
    }

    /// <inheritdoc />
    public Task<Result<string?>> GetDefinitionAsync(
        IDatabaseSession session, CatalogFolderKind folder, CatalogItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Task.FromResult(Result<string?>.Success(item.Property("definition")));
    }

    /// <inheritdoc />
    public Result<CatalogScript> BuildAction(
        CatalogFolderKind folder, CatalogActionKind action, CatalogItem? item, IReadOnlyDictionary<string, string> values) =>
        Error.Unsupported("catalog.action_unsupported", "This connector is read only.");
}
