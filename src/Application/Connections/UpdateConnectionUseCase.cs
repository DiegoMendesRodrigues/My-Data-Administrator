using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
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
/// Edits a profile (RF-MDA-001). A new secret is stored before the profile is saved and the old
/// one deleted only after; a failed save deletes the new secret, so no state loses its password.
/// Open sessions keep the settings they were opened with.
/// </summary>
internal sealed partial class UpdateConnectionUseCase(
    IConnectionProfileRepository profiles,
    IConnectorRegistry connectors,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILogger<UpdateConnectionUseCase> logger) : IUpdateConnectionUseCase
{
    public async Task<Result<ConnectionProfileDto>> ExecuteAsync(UpdateConnectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Id == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        if (!EnumParsing.TryParseName<EnvironmentKind>(request.Environment, out var environment))
        {
            return ApplicationErrors.EnvironmentInvalid(request.Environment);
        }

        if (!EnumParsing.TryParseName<AuthenticationKind>(request.Authentication, out var authentication))
        {
            return ApplicationErrors.AuthenticationInvalid(request.Authentication);
        }

        if (request.Secret == SecretUpdate.Replace && string.IsNullOrEmpty(request.SecretValue))
        {
            return ApplicationErrors.SecretRequired;
        }

        var found = await profiles.GetAsync(new ConnectionId(request.Id), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var profile = found.Value;
        if (connectors.TryGet(profile.ConnectorId, out var connector))
        {
            var invalid = ProviderOptionRules.CheckAuthentication(connector.Descriptor, authentication, request.RequireTls)
                ?? ProviderOptionRules.Check(connector.Descriptor, request.ProviderOptions)
                ?? ProviderOptionRules.CheckTls(connector.Descriptor, request.ProviderOptions, request.RequireTls);
            if (invalid is not null)
            {
                return invalid;
            }
        }

        var oldSecret = profile.Secret;
        var updated = profile.Update(
            request.Name, environment, authentication, request.Endpoint, request.DatabaseOrCatalog, request.UserName,
            request.ReadOnly, request.RequireTls, request.ConnectTimeoutSeconds, request.Group, timeProvider.GetUtcNow(), request.ProviderOptions);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        SecretReference? newSecret = null;
        if (request.Secret == SecretUpdate.Replace)
        {
            var stored = await secrets.StoreAsync(request.SecretValue.AsMemory(), cancellationToken);
            if (stored.IsFailure)
            {
                return stored.Error;
            }

            newSecret = stored.Value;
            profile.ReplaceSecret(newSecret, timeProvider.GetUtcNow());
        }
        else if (request.Secret == SecretUpdate.Clear)
        {
            profile.ReplaceSecret(null, timeProvider.GetUtcNow());
        }

        var saved = await profiles.UpdateAsync(profile, cancellationToken);
        if (saved.IsFailure)
        {
            if (newSecret is not null)
            {
                await DeleteSecretAsync(newSecret, profile.Id).ConfigureAwait(false);
            }

            return saved.Error;
        }

        if (request.Secret != SecretUpdate.Keep && oldSecret is not null)
        {
            await DeleteSecretAsync(oldSecret, profile.Id).ConfigureAwait(false);
        }

        LogUpdated(logger, profile.Id, request.Secret);
        return profile.ToDto();
    }

    private async Task DeleteSecretAsync(SecretReference secret, ConnectionId id)
    {
        // Cleanup runs even if the caller cancelled.
        var deleted = await secrets.DeleteAsync(secret, CancellationToken.None).ConfigureAwait(false);
        if (deleted.IsFailure)
        {
            LogOrphanSecret(logger, id, deleted.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection profile {ConnectionId} updated (secret: {SecretUpdate})")]
    private static partial void LogUpdated(ILogger logger, ConnectionId connectionId, SecretUpdate secretUpdate);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove an unused secret of connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
