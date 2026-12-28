using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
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
        var references = new[] { source.Secret, source.Route?.Secret, source.Route?.Proxy?.Secret };
        var copies = new SecretReference?[references.Length];
        for (var i = 0; i < references.Length; i++)
        {
            if (references[i] is not { } original)
            {
                continue;
            }

            var lease = await secrets.AcquireAsync(original, cancellationToken);
            if (lease.IsFailure)
            {
                await DeleteCopiesAsync(copies, copy.Id);
                return lease.Error;
            }

            using (lease.Value)
            {
                var stored = await secrets.StoreAsync(lease.Value.Value, cancellationToken);
                if (stored.IsFailure)
                {
                    await DeleteCopiesAsync(copies, copy.Id);
                    return stored.Error;
                }

                copies[i] = stored.Value;
            }
        }

        if (copies[0] is not null)
        {
            copy.ReplaceSecret(copies[0], timeProvider.GetUtcNow());
        }

        copy.ReplaceRouteSecrets(copies[1], copies[2], timeProvider.GetUtcNow());

        var saved = await profiles.AddAsync(copy, cancellationToken);
        if (saved.IsFailure)
        {
            await DeleteCopiesAsync(copies, copy.Id);
            return saved.Error;
        }

        LogDuplicated(logger, source.Id, copy.Id);
        return copy.ToDto();
    }

    private async Task DeleteCopiesAsync(IEnumerable<SecretReference?> copies, ConnectionId id)
    {
        foreach (var secret in copies.OfType<SecretReference>())
        {
            var deleted = await secrets.DeleteAsync(secret, CancellationToken.None).ConfigureAwait(false);
            if (deleted.IsFailure)
            {
                LogOrphanSecret(logger, id, deleted.Error.Code);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection profile {SourceId} duplicated as {ConnectionId}")]
    private static partial void LogDuplicated(ILogger logger, ConnectionId sourceId, ConnectionId connectionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove the secret of unsaved connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
