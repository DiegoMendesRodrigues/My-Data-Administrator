using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Connections;

/// <summary>Lifecycle state of a database session.</summary>
public enum SessionState
{
    /// <summary>The session is being opened.</summary>
    Opening,

    /// <summary>The session is open and usable.</summary>
    Open,

    /// <summary>The session is closing.</summary>
    Closing,

    /// <summary>The session is closed.</summary>
    Closed,

    /// <summary>The session failed and cannot be used.</summary>
    Faulted,
}

/// <summary>Public description of an open or recently closed session.</summary>
/// <param name="SessionId">Session identifier.</param>
/// <param name="ConnectionId">Profile the session belongs to.</param>
/// <param name="ConnectorId">Connector serving the session.</param>
/// <param name="ServerIdentity">Server name or identity reported by the connector.</param>
/// <param name="ServerVersion">Server version, if known.</param>
/// <param name="OpenedAtUtc">When the session was opened (UTC).</param>
/// <param name="State">Current state.</param>
public sealed record SessionDescriptor(
    SessionId SessionId,
    ConnectionId ConnectionId,
    ConnectorId ConnectorId,
    string ServerIdentity,
    string? ServerVersion,
    DateTimeOffset OpenedAtUtc,
    SessionState State)
{
    /// <summary>The database opened instead of the connection's own; null for the connection's own (ADR-MDA-072).</summary>
    public string? Database { get; init; }
}
