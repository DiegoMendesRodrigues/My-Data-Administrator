using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Metadata;

/// <summary>Gets the DDL of an object (RF-MDA-011), checking the declared capability first (RF-MDA-015).</summary>
internal sealed class GetCreateScriptUseCase(ISessionManager sessions) : IGetCreateScriptUseCase
{
    public async Task<Result<string>> ExecuteForEditAsync(Guid sessionId, string objectId, CancellationToken cancellationToken)
    {
        var script = await ExecuteAsync(sessionId, objectId, cancellationToken);
        if (script.IsFailure)
        {
            return script;
        }

        return sessions.TryGet(new SessionId(sessionId), out var handle)
            ? handle.Connector.AdminActions.BuildObjectDefinitionForEdit(objectId, script.Value)
            : ApplicationErrors.SessionNotFound;
    }

    public async Task<Result<string>> ExecuteAsync(Guid sessionId, string objectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(objectId))
        {
            return ApplicationErrors.ObjectIdRequired;
        }

        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.MetadataCreateScript).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.MetadataCreateScript);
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
                return await handle.Connector.MetadataProvider.GetCreateScriptAsync(handle.Session, objectId, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<string>.Cancelled();
            }
        }
    }
}
