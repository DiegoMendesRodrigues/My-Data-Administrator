using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>Walks the metadata tree of a session down to its tables (databases and schemas on the way), at most three levels deep.</summary>
internal sealed class ListTablesUseCase(ISessionManager sessions) : IListTablesUseCase
{
    public async Task<Result<IReadOnlyList<TableRefDto>>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            return await TableWalk.ListAsync(handle, linked.Token);
        }
    }
}

/// <summary>The tables of the database of a session: also the scope of the search of data (ADR-MDA-074).</summary>
internal static class TableWalk
{
    private const int MaxDepth = 3;

    /// <summary>Most tables listed; a list of exactly this size may have been cut.</summary>
    public const int MaxTables = Contracts.Search.DataSearchPlanDto.MaxTables;

    // The largest page the relational connectors give: each page makes the server list the whole level again.
    private const int PageSize = Metadata.ListMetadataUseCase.MaxPageSize;

    public static async Task<Result<IReadOnlyList<TableRefDto>>> ListAsync(SessionHandle handle, CancellationToken cancellationToken)
    {
        var tables = new List<TableRefDto>();
        try
        {
            var failure = await WalkAsync(handle, null, 0, tables, cancellationToken);
            if (failure is not null)
            {
                return failure;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<IReadOnlyList<TableRefDto>>.Cancelled();
        }

        return tables.OrderBy(t => t.Schema, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static async Task<Error?> WalkAsync(SessionHandle handle, string? parentId, int depth, List<TableRefDto> tables, CancellationToken cancellationToken)
    {
        var offset = 0;
        string? previousFirst = null;
        while (tables.Count < MaxTables)
        {
            var token = offset == 0 ? null : offset.ToString(CultureInfo.InvariantCulture);
            var page = await handle.Connector.MetadataProvider.GetChildrenAsync(
                handle.Session, new MetadataQuery(parentId, null, null, PageSize, token), cancellationToken);
            if (page.IsFailure)
            {
                return page.Error;
            }

            // A connector without paging answers the same list again: a level with exactly PageSize items would never end.
            var first = page.Value.Count > 0 ? page.Value[0].Id : null;
            if (first is null || first == previousFirst)
            {
                break;
            }

            previousFirst = first;
            foreach (var item in page.Value)
            {
                // A foreign table is not a destination: its data is not in the database.
                if (item.Kind == DatabaseObjectKind.Table && !item.IsForeign && tables.Count < MaxTables)
                {
                    tables.Add(new TableRefDto(item.Id, item.Schema, item.Name));
                }
                else if (item.Kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema && depth < MaxDepth)
                {
                    var failure = await WalkAsync(handle, item.Id, depth + 1, tables, cancellationToken);
                    if (failure is not null)
                    {
                        return failure;
                    }
                }
            }

            if (page.Value.Count != PageSize)
            {
                break;
            }

            offset += PageSize;
        }

        return null;
    }
}
