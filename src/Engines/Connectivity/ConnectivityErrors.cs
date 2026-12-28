using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Connectivity;

internal static class ConnectivityErrors
{
    public static Error SessionNotFound { get; } = Error.NotFound("session.not_found", "The session is not open.");

    public static Error RouteUnsupported { get; } = Error.Unsupported("connection.route_unsupported", "This connector does not support a tunnel or proxy.");

    public static Error HostKeyUnknown { get; } = new("ssh.host_key_unknown", "The key of the SSH server was not confirmed yet.", ErrorCategory.Network);

    public static Error TunnelClosed { get; } = Error.Conflict("ssh.tunnel_closed", "The tunnel was closed.");

    public static Error ConnectorUnknown(string connectorId) =>
        Error.Validation("connection.connector_unknown", $"Connector '{connectorId}' is not available.");

    public static Error DatabaseNotSelectable =>
        Error.Validation("session.database_not_selectable", "This connection cannot open another database.");

    public static Error SessionLimitReached(int max) =>
        Error.Conflict("session.limit_reached", $"This connection already has {max} open sessions.");
}
