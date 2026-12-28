using System.Text.Json;
using System.Text.Json.Serialization;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>The <c>network_route</c> column: the route settings and the references of its secrets, never a secret.</summary>
internal static class NetworkRouteJson
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string? Write(NetworkRoute? route) =>
        route is null ? null : JsonSerializer.Serialize(new Document(FormatVersion, route), Options);

    public static NetworkRoute? Read(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var document = JsonSerializer.Deserialize<Document>(text, Options);
        if (document is not { Version: FormatVersion, Route: { } route })
        {
            // Connecting directly instead would send the password somewhere the user did not choose.
            throw new InvalidOperationException("The network route of a connection is in an unknown format.");
        }

        var checkedRoute = NetworkRoute.Create(
            route.Kind, route.Host, route.Port, route.UserName, route.SshAuth, route.PrivateKeyPath, route.Secret, route.Proxy);
        return checkedRoute.IsSuccess
            ? checkedRoute.Value
            : throw new InvalidOperationException($"The network route of a connection is invalid: {checkedRoute.Error.Code}.");
    }

    private sealed record Document(int Version, NetworkRoute Route);
}
