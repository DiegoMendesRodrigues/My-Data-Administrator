using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Copies a profile (RF-MDA-001). The secret is read into a short lease and stored again under a
/// new reference, so each profile owns its own secret.
/// </summary>
internal sealed partial class DuplicateConnectionUseCase(
    IConnectionProfileRepository profiles,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILogger<DuplicateConnectionUseCase> logger) : IDuplicateConnectionUseCase
{
    public async Task<Result<ConnectionProfileDto>> ExecuteAsync(Guid connectionId, string newName, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var found = await profiles.GetAsync(new ConnectionId(connectionId), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var source = found.Value;
        var created = source.Duplicate(newName, timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error;
        }

        var copy = created.Value;
        if (source.Secret is not null)
        {
            var lease = await secrets.AcquireAsync(source.Secret, cancellationToken);
            if (lease.IsFailure)
            {
                return lease.Error;
            }

            using (lease.Value)
            {
                var stored = await secrets.StoreAsync(lease.Value.Value, cancellationToken);
                if (stored.IsFailure)
                {
                    return stored.Error;
                }

                copy.ReplaceSecret(stored.Value, timeProvider.GetUtcNow());
            }
        }

        var saved = await profiles.AddAsync(copy, cancellationToken);
        if (saved.IsFailure)
        {
            if (copy.Secret is not null)
            {
                var deleted = await secrets.DeleteAsync(copy.Secret, CancellationToken.None);
                if (deleted.IsFailure)
                {
                    LogOrphanSecret(logger, copy.Id, deleted.Error.Code);
                }
            }

            return saved.Error;
        }

        LogDuplicated(logger, source.Id, copy.Id);
        return copy.ToDto();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection profile {SourceId} duplicated as {ConnectionId}")]
    private static partial void LogDuplicated(ILogger logger, ConnectionId sourceId, ConnectionId connectionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove the secret of unsaved connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
