using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Sessions;

/// <summary>
/// Owns open sessions: opens them with a temporary secret lease, tracks active operations and
/// cancels them before disposing a session (DADS §11).
/// </summary>
public interface ISessionManager
{
    /// <summary>Opens a new session for a saved profile.</summary>
    Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, CancellationToken cancellationToken);

    /// <summary>Cancels the session's operations and closes it.</summary>
    Task<Result<Unit>> CloseAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Finds an open session.</summary>
    bool TryGet(SessionId sessionId, [NotNullWhen(true)] out SessionHandle? handle);

    /// <summary>Descriptors of the open sessions.</summary>
    IReadOnlyCollection<SessionDescriptor> GetActiveSessions();
}

/// <summary>An open session with its context and effective capabilities.</summary>
public sealed class SessionHandle : IAsyncDisposable
{
    /// <summary>The connector session.</summary>
    public required IDatabaseSession Session { get; init; }

    /// <summary>Connection facts used by safety checks.</summary>
    public required ConnectionContext Context { get; init; }

    /// <summary>Capabilities effective for this session.</summary>
    public required CapabilityManifest Capabilities { get; init; }

    /// <summary>Connector serving the session.</summary>
    public required IDatabaseConnector Connector { get; init; }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
