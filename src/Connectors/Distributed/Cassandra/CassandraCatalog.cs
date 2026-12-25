using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>Roles and nodes of Cassandra (ADR-MDA-071), with the connector's own <c>SELECT</c>.</summary>
internal static class CassandraCatalog
{
    public static ReadOnlyCatalogProvider Build(IQueryExecutor executor) => new(
        CassandraErrors.From,
        new(CatalogFolderKind.Roles, CatalogGroup.Database,
            (s, ct) => ReadAsync(executor, s, "SELECT role AS name, can_login, is_superuser, member_of FROM system_auth.roles", ct)),
        new(CatalogFolderKind.Nodes, CatalogGroup.SystemInfo, (s, ct) => NodesAsync(executor, s, ct)));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> NodesAsync(IQueryExecutor executor, IDatabaseSession session, CancellationToken cancellationToken)
    {
        var local = await ReadAsync(executor, session,
            "SELECT host_id AS name, data_center, rack, release_version, cluster_name FROM system.local", cancellationToken).ConfigureAwait(false);
        if (local.IsFailure)
        {
            return local;
        }

        var peers = await ReadAsync(executor, session,
            "SELECT host_id AS name, data_center, rack, release_version FROM system.peers", cancellationToken).ConfigureAwait(false);
        return peers.IsFailure ? peers : local.Value.Concat(peers.Value).ToArray();
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ReadAsync(
        IQueryExecutor executor, IDatabaseSession session, string query, CancellationToken cancellationToken)
    {
        var run = await executor.ExecuteAsync(session, new DatabaseCommand(query, new Dictionary<string, object?>(), 60, true), null, cancellationToken)
            .ConfigureAwait(false);
        if (run.IsFailure)
        {
            return run.IsCancelled ? Result<IReadOnlyList<CatalogItem>>.Cancelled() : run.Error!;
        }

        var items = new List<CatalogItem>();
        if (run.Value.ResultSets.Count > 0)
        {
            var set = run.Value.ResultSets[0];
            await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                items.Add(CatalogItem.FromColumns(set.Columns.Select((c, i) => (c.Name, i < row.Count ? row[i] : null))));
            }
        }

        return items;
    }
}
