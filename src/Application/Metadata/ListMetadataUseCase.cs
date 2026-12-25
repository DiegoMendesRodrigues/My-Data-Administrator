using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Metadata;

/// <summary>Lists metadata of an open session, checking the declared capability first.</summary>
internal sealed class ListMetadataUseCase(ISessionManager sessions) : IListMetadataUseCase
{
    /// <summary>Largest page a caller may request.</summary>
    public const int MaxPageSize = 10_001;

    public async Task<Result<IReadOnlyList<DatabaseObject>>> ExecuteAsync(
        Guid sessionId,
        MetadataQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.PageSize is < 1 or > MaxPageSize)
        {
            return ApplicationErrors.PageSizeOutOfRange(MaxPageSize);
        }

        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.MetadataBrowse).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.MetadataBrowse);
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await handle.Connector.MetadataProvider.GetChildrenAsync(handle.Session, query, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<IReadOnlyList<DatabaseObject>>.Cancelled();
            }
        }
    }
}
