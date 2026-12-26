using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Search of objects in MongoDB and FerretDB (ADR-MDA-074): collections, views, indexes and the fields seen in the sample the
/// explorer reads. There is no catalog query, so it walks the metadata of the connector.
/// </summary>
internal sealed class MongoDbObjectSearchProvider(IMetadataProvider metadata) : IObjectSearchProvider
{
    private const int PageSize = 10_000;

    public IReadOnlyList<ObjectSearchStep> BuildSteps(ObjectSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. new[] { FoundObjectKind.Table, FoundObjectKind.Column, FoundObjectKind.View, FoundObjectKind.Index }
            .Where(query.Kinds.Contains)
            .Select(kind => new ObjectSearchStep(kind, null, (session, token) => ReadAsync(session, kind, query.Term, token)))];
    }

    private async Task<Result<IReadOnlyList<FoundObject>>> ReadAsync(
        IDatabaseSession session, FoundObjectKind kind, string term, CancellationToken cancellationToken)
    {
        var found = new List<FoundObject>();
        var databases = await ListAsync(session, null, null, cancellationToken).ConfigureAwait(false);
        if (databases.IsFailure)
        {
            return databases;
        }

        foreach (var database in databases.Value.Select(o => o.Name).ToList())
        {
            var collections = await ListAsync(session, MongoDbObjectId.Database(database), null, cancellationToken).ConfigureAwait(false);
            if (collections.IsFailure)
            {
                return collections;
            }

            foreach (var collection in collections.Value)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var isView = collection.Kind == FoundObjectKind.View;
                if (kind is FoundObjectKind.Table or FoundObjectKind.View)
                {
                    if (isView == (kind == FoundObjectKind.View) && Contains(collection.Name, term))
                    {
                        found.Add(new FoundObject(kind, database, null, collection.Name, false));
                    }

                    continue;
                }

                // Views have no indexes and their fields come from the collection they read.
                if (isView)
                {
                    continue;
                }

                var children = await ListAsync(
                    session, MongoDbObjectId.Collection(database, collection.Name),
                    kind == FoundObjectKind.Column ? DatabaseObjectKind.Column : DatabaseObjectKind.Index, cancellationToken).ConfigureAwait(false);
                if (children.IsFailure)
                {
                    return children;
                }

                found.AddRange(children.Value.Where(c => Contains(c.Name, term))
                    .Select(c => new FoundObject(kind, database, collection.Name, c.Name, false)));
            }
        }

        return Result<IReadOnlyList<FoundObject>>.Success(found);
    }

    private static bool Contains(string name, string term) => name.Contains(term, StringComparison.OrdinalIgnoreCase);

    // The metadata of a level, as found objects (name and whether it is a view).
    private async Task<Result<IReadOnlyList<FoundObject>>> ListAsync(
        IDatabaseSession session, string? parentId, DatabaseObjectKind? kind, CancellationToken cancellationToken)
    {
        var loaded = await metadata.GetChildrenAsync(session, new MetadataQuery(parentId, kind, null, PageSize, null), cancellationToken)
            .ConfigureAwait(false);
        return loaded.IsFailure
            ? loaded.IsCancelled ? Result<IReadOnlyList<FoundObject>>.Cancelled() : loaded.Error!
            : Result<IReadOnlyList<FoundObject>>.Success([.. loaded.Value.Select(o =>
                new FoundObject(o.Kind == DatabaseObjectKind.View ? FoundObjectKind.View : FoundObjectKind.Table, o.Schema, null, o.Name, false))]);
    }
}
