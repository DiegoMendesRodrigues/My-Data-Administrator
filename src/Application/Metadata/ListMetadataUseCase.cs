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
    public const int MaxPageSize = 1000;

    public Task<Result<IReadOnlyList<DatabaseObject>>> ExecuteAsync(
        Guid sessionId,
        MetadataQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.PageSize is < 1 or > MaxPageSize)
        {
            return Fail(ApplicationErrors.PageSizeOutOfRange(MaxPageSize));
        }

        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return Fail(ApplicationErrors.SessionNotFound);
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.MetadataBrowse).IsUsable())
        {
            return Fail(ApplicationErrors.CapabilityUnsupported(CapabilityKeys.MetadataBrowse));
        }

        return handle.Connector.MetadataProvider.GetChildrenAsync(handle.Session, query, cancellationToken);
    }

    private static Task<Result<IReadOnlyList<DatabaseObject>>> Fail(Error error) =>
        Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Failure(error));
}
