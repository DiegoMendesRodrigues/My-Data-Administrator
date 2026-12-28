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
/// Validates the request, stores the secret in the OS secret store and saves the profile. The
/// secret is stored only after validation, and deleted again if saving the profile fails.
/// </summary>
internal sealed partial class CreateConnectionUseCase(
    IConnectorRegistry connectors,
    IConnectionProfileRepository profiles,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILogger<CreateConnectionUseCase> logger) : ICreateConnectionUseCase
{
    public async Task<Result<ConnectionProfileDto>> ExecuteAsync(
        CreateConnectionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ConnectorId)
            || !connectors.TryGet(new ConnectorId(request.ConnectorId), out var connector))
        {
            return ApplicationErrors.ConnectorUnknown(request.ConnectorId ?? string.Empty);
        }

        if (!EnumParsing.TryParseName<EnvironmentKind>(request.Environment, out var environment))
        {
            return ApplicationErrors.EnvironmentInvalid(request.Environment);
        }

        if (!EnumParsing.TryParseName<AuthenticationKind>(request.Authentication, out var authentication))
        {
            return ApplicationErrors.AuthenticationInvalid(request.Authentication);
        }

        if ((ProviderOptionRules.CheckAuthentication(connector.Descriptor, authentication, request.RequireTls)
            ?? ProviderOptionRules.CheckTls(connector.Descriptor, request.ProviderOptions, request.RequireTls)) is { } authError)
        {
            return authError;
        }

        if (ProviderOptionRules.Check(connector.Descriptor, request.ProviderOptions) is { } optionError)
        {
            return optionError;
        }

        var route = RouteRules.Build(request.Route, connector.Descriptor, request.ProviderOptions, request.RequireTls);
        if (route.IsFailure)
        {
            return route.Error;
        }

        var created = ConnectionProfile.Create(
            request.Name,
            new ConnectorId(connector.Descriptor.Id),
            environment,
            authentication,
            request.Endpoint,
            request.DatabaseOrCatalog,
            request.UserName,
            secret: null,
            request.ReadOnly,
            request.RequireTls,
            request.ConnectTimeoutSeconds,
            timeProvider.GetUtcNow(),
            request.Group,
            request.ProviderOptions,
            route.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var profile = created.Value;
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.IsNullOrEmpty(request.SecretValue))
        {
            var stored = await secrets.StoreAsync(request.SecretValue.AsMemory(), cancellationToken);
            if (stored.IsFailure)
            {
                return stored.Error;
            }

            profile.ReplaceSecret(stored.Value, timeProvider.GetUtcNow());
        }

        var routeSecrets = await StoreRouteSecretsAsync(profile, request, cancellationToken);
        if (routeSecrets.IsFailure)
        {
            return routeSecrets.Error;
        }

        var saved = await SaveOrRollbackSecretAsync(profile, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        LogCreated(logger, profile.Id, profile.ConnectorId.Value, profile.Environment);
        return profile.ToDto();
    }

    private async Task<Result<Unit>> StoreRouteSecretsAsync(
        ConnectionProfile profile, CreateConnectionRequest request, CancellationToken cancellationToken)
    {
        if (profile.Route is null)
        {
            return Result.Success();
        }

        SecretReference? routeSecret = null;
        SecretReference? proxySecret = null;
        if (!string.IsNullOrEmpty(request.RouteSecretValue))
        {
            var stored = await secrets.StoreAsync(request.RouteSecretValue.AsMemory(), cancellationToken);
            if (stored.IsFailure)
            {
                await DeleteAllAsync(profile).ConfigureAwait(false);
                return stored.Error;
            }

            routeSecret = stored.Value;
            profile.ReplaceRouteSecrets(routeSecret, null, timeProvider.GetUtcNow());
        }

        if (profile.Route.Proxy is not null && !string.IsNullOrEmpty(request.ProxySecretValue))
        {
            var stored = await secrets.StoreAsync(request.ProxySecretValue.AsMemory(), cancellationToken);
            if (stored.IsFailure)
            {
                await DeleteAllAsync(profile).ConfigureAwait(false);
                return stored.Error;
            }

            proxySecret = stored.Value;
        }

        profile.ReplaceRouteSecrets(routeSecret, proxySecret, timeProvider.GetUtcNow());
        return Result.Success();
    }

    // Do not leave orphan secrets behind; cleanup runs even if cancelled.
    private async Task DeleteAllAsync(ConnectionProfile profile)
    {
        foreach (var secret in profile.AllSecrets)
        {
            var deleted = await secrets.DeleteAsync(secret, CancellationToken.None).ConfigureAwait(false);
            if (deleted.IsFailure)
            {
                LogOrphanSecret(logger, profile.Id, deleted.Error.Code);
            }
        }
    }

    private async Task<Result<Unit>> SaveOrRollbackSecretAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        var committed = false;
        try
        {
            var saved = await profiles.AddAsync(profile, cancellationToken);
            committed = saved.IsSuccess;
            return saved;
        }
        finally
        {
            if (!committed)
            {
                await DeleteAllAsync(profile).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Connection profile {ConnectionId} created (connector {ConnectorId}, environment {Environment})")]
    private static partial void LogCreated(
        ILogger logger, ConnectionId connectionId, string connectorId, EnvironmentKind environment);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Could not remove the secret of unsaved connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
