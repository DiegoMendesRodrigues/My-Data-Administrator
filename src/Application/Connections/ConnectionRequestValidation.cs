using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Connections;

/// <summary>The checks of a new connection, the same whether it is saved or only tested.</summary>
internal static class ConnectionRequestValidation
{
    /// <summary>The profile the request describes, without its secrets, and its connector.</summary>
    /// <param name="request">What the user typed.</param>
    /// <param name="connectors">Registered connectors.</param>
    /// <param name="now">Creation time.</param>
    /// <param name="nameRequired">Without it, a request with no name takes the name of the connector: a test needs none.</param>
    public static Result<(ConnectionProfile Profile, IDatabaseConnector Connector)> Build(
        CreateConnectionRequest request, IConnectorRegistry connectors, DateTimeOffset now, bool nameRequired)
    {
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
            !nameRequired && string.IsNullOrWhiteSpace(request.Name) ? connector.Descriptor.DisplayName : request.Name,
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
            now,
            request.Group,
            request.ProviderOptions,
            route.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        return (created.Value, connector);
    }
}
