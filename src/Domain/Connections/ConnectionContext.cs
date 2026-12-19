using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Connections;

/// <summary>
/// Immutable facts about a connection that connectors and safety checks need, without secrets.
/// </summary>
/// <param name="ConnectionId">Profile identifier.</param>
/// <param name="ConnectorId">Connector serving the profile.</param>
/// <param name="Environment">Environment the profile points to.</param>
/// <param name="ReadOnly">Whether only read operations are allowed.</param>
/// <param name="DatabaseOrCatalog">Default database or catalog.</param>
public sealed record ConnectionContext(
    ConnectionId ConnectionId,
    ConnectorId ConnectorId,
    EnvironmentKind Environment,
    bool ReadOnly,
    string? DatabaseOrCatalog);
