using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Connectivity;

internal static class ConnectivityErrors
{
    public static Error SessionNotFound { get; } = Error.NotFound("session.not_found", "The session is not open.");

    public static Error ConnectorUnknown(string connectorId) =>
        Error.Validation("connection.connector_unknown", $"Connector '{connectorId}' is not available.");

    public static Error SessionLimitReached(int max) =>
        Error.Conflict("session.limit_reached", $"This connection already has {max} open sessions.");
}
