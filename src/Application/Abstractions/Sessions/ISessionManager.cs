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
    Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, CancellationToken cancellationToken) =>
        OpenAsync(connectionId, null, cancellationToken);

    /// <summary>
    /// Opens a session for a saved profile in another database of its server (ADR-MDA-072); a null
    /// <paramref name="database"/> is the connection's own.
    /// </summary>
    Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, string? database, CancellationToken cancellationToken);

    /// <summary>Cancels the session's operations and closes it.</summary>
    Task<Result<Unit>> CloseAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Calls <paramref name="use"/> with the settings of the connection of an open session, with its secret read again and
    /// discarded afterwards. For driver operations that do not run on the open connection; the session keeps no password.
    /// </summary>
    Task<Result<Unit>> WithConnectionOptionsAsync(
        SessionId sessionId, Func<ConnectionOptions, Task<Result<Unit>>> use, CancellationToken cancellationToken) =>
        Task.FromResult<Result<Unit>>(Error.Unsupported("session.options_unavailable", "This session cannot provide its connection settings."));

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

    /// <summary>
    /// Tracks the session's operations so that closing it cancels them first. Sessions not owned
    /// by a session manager use a lifetime that never closes.
    /// </summary>
    public ISessionLifetime Lifetime { get; init; } = UnmanagedSessionLifetime.Instance;

    /// <summary>The manual transaction of the session.</summary>
    public ManualTransactionState Transaction { get; } = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Session.DisposeAsync();
}

/// <summary>Lifetime of a managed session, shared by the operations that run on it.</summary>
public interface ISessionLifetime
{
    /// <summary>Signalled when the session starts closing; operations must stop.</summary>
    CancellationToken Closing { get; }

    /// <summary>
    /// Registers an operation. Returns false when the session is closing. Dispose
    /// <paramref name="operation"/> when the operation ends.
    /// </summary>
    bool TryBeginOperation([NotNullWhen(true)] out IDisposable? operation);
}

internal sealed class UnmanagedSessionLifetime : ISessionLifetime, IDisposable
{
    public static UnmanagedSessionLifetime Instance { get; } = new();

    public CancellationToken Closing => CancellationToken.None;

    public bool TryBeginOperation([NotNullWhen(true)] out IDisposable? operation)
    {
        operation = this;
        return true;
    }

    public void Dispose()
    {
    }
}
