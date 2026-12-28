using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Maps connection profiles to DTOs.</summary>
internal static class ConnectionMapping
{
    public static ConnectionProfileDto ToDto(this ConnectionProfile profile) =>
        new(
            profile.Id.Value,
            profile.Name,
            profile.ConnectorId.Value,
            profile.Environment.ToString(),
            profile.Authentication.ToString(),
            profile.Endpoint,
            profile.DatabaseOrCatalog,
            profile.UserName,
            profile.ReadOnly,
            profile.RequireTls,
            profile.ConnectTimeoutSeconds,
            profile.HasStoredSecret,
            profile.Group,
            new Dictionary<string, string>(profile.ProviderOptions),
            profile.Route.ToDto());
}
