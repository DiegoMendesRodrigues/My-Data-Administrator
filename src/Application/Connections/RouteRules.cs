using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Turns the route of a request into the domain route and checks it against the connector (ADR-MDA-088).</summary>
internal static class RouteRules
{
    public static Result<NetworkRoute?> Build(
        NetworkRouteDto? request, ConnectorDescriptor descriptor, IReadOnlyDictionary<string, string>? options, bool requireTls)
    {
        if (request is null)
        {
            return Result<NetworkRoute?>.Success(null);
        }

        var parsed = Parse(request);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var route = parsed.Value;
        var needed = route.Kind == NetworkRouteKind.Socks5 ? NetworkModes.Socks5 : NetworkModes.SshForward | NetworkModes.Socks5;
        if ((descriptor.Network.Modes & needed) == 0)
        {
            return Error.Unsupported("connection.route_unsupported", $"The connector '{descriptor.Id}' does not support this kind of route.");
        }

        var mode = options?.FirstOrDefault(o => string.Equals(o.Key, TlsOptionKeys.Mode, StringComparison.OrdinalIgnoreCase)).Value;
        var verifies = mode is null ? requireTls : TlsModes.Validates(mode);
        if (route.Kind == NetworkRouteKind.Ssh && verifies && !descriptor.Network.VerifyFullThroughTunnel)
        {
            return ConnectionOptions.VerifyFullUnsupportedThroughTunnel;
        }

        return route;
    }

    public static Result<NetworkRoute> Parse(NetworkRouteDto request)
    {
        if (!Enum.TryParse<NetworkRouteKind>(request.Kind, ignoreCase: false, out var kind) || !Enum.IsDefined(kind)
            || !Enum.TryParse<SshAuthKind>(request.SshAuth, ignoreCase: false, out var auth) || !Enum.IsDefined(auth))
        {
            return Error.Validation("connection.route_invalid", "Unknown route or authentication kind.");
        }

        ProxyHop? proxy = null;
        if (request.Proxy is { } hop)
        {
            if (!Enum.TryParse<ProxyHopKind>(hop.Kind, ignoreCase: false, out var hopKind) || !Enum.IsDefined(hopKind))
            {
                return Error.Validation("connection.route_invalid", "Unknown proxy kind.");
            }

            proxy = new ProxyHop(hopKind, hop.Host, hop.Port, hop.UserName, null);
        }

        return NetworkRoute.Create(kind, request.Host, request.Port, request.UserName, auth, request.PrivateKeyPath, null, proxy);
    }

    public static NetworkRouteDto? ToDto(this NetworkRoute? route) => route is null
        ? null
        : new NetworkRouteDto(
            route.Kind.ToString(), route.Host, route.Port, route.UserName, route.SshAuth.ToString(), route.PrivateKeyPath,
            route.Proxy is { } proxy ? new ProxyHopDto(proxy.Kind.ToString(), proxy.Host, proxy.Port, proxy.UserName) : null);
}
