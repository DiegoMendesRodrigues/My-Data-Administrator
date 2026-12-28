using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Deletes a profile and then its secret (RF-MDA-001). Refused while the profile has open
/// sessions; the user confirms the target in the interface first (RF-MDA-014).
/// </summary>
internal sealed partial class DeleteConnectionUseCase(
    IConnectionProfileRepository profiles,
    ISecretStore secrets,
    ISessionManager sessions,
    ILogger<DeleteConnectionUseCase> logger) : IDeleteConnectionUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var id = new ConnectionId(connectionId);
        if (sessions.GetActiveSessions().Any(s => s.ConnectionId == id))
        {
            return ApplicationErrors.ConnectionInUse;
        }

        var found = await profiles.GetAsync(id, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var deleted = await profiles.DeleteAsync(id, cancellationToken);
        if (deleted.IsFailure)
        {
            return deleted.Error;
        }

        foreach (var secret in found.Value.AllSecrets)
        {
            var removed = await secrets.DeleteAsync(secret, CancellationToken.None);
            if (removed.IsFailure)
            {
                LogOrphanSecret(logger, id, removed.Error.Code);
            }
        }

        LogDeleted(logger, id);
        return Result.Success();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection profile {ConnectionId} deleted")]
    private static partial void LogDeleted(ILogger logger, ConnectionId connectionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove the secret of deleted connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
