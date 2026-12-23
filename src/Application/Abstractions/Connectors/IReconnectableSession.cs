using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Gives <paramref name="use"/> the options to open the connection again, with a secret lease that lives only for that call.
/// </summary>
public delegate Task<Result<Unit>> ConnectionOptionsSource(
    Func<ConnectionOptions, Task<Result<Unit>>> use,
    CancellationToken cancellationToken);

/// <summary>
/// A session that stays usable when the server drops the connection: it keeps the connection alive while idle and opens
/// it again before the next operation. No statement is ever run a second time (ADR-MDA-056, RNF-MDA-005).
/// </summary>
public interface IReconnectableSession : IDatabaseSession
{
    /// <summary>Gives the session the means to connect again.</summary>
    void AttachReconnection(ConnectionOptionsSource source);

    /// <summary>Whether the connection was opened again since the last call; the state of the server session was lost.</summary>
    bool ConsumeReconnected();
}
