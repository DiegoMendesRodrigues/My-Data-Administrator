using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>
/// Owns the open sessions (DADS §11): limits sessions per connection, tracks operations, cancels
/// them before disposing a session, and never closes the same session twice.
/// </summary>
/// <remarks>
/// Singleton. The profile repository is scoped, so each open creates its own DI scope.
/// </remarks>
internal sealed partial class SessionManager(
    IServiceScopeFactory scopes,
    IConnectorRegistry connectors,
    ICredentialSource credentials,
    IConnectionTransport transport,
    ConnectivityOptions options,
    ILogger<SessionManager> logger) : ISessionManager, IAsyncDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<SessionId, Entry> _sessions = [];
    private readonly Dictionary<ConnectionId, int> _countByConnection = [];
    private bool _disposed;

    public async Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, string? database, CancellationToken cancellationToken)
    {
        ConnectionProfile profile;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var found = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
                .GetAsync(connectionId, cancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return found.Error;
            }

            profile = found.Value;
        }

        if (!connectors.TryGet(profile.ConnectorId, out var connector))
        {
            return ConnectivityErrors.ConnectorUnknown(profile.ConnectorId.Value);
        }

        // Another database of the server is the same profile, credential and limit, pointed elsewhere (ADR-MDA-072).
        if (database is not null)
        {
            if (connector.Descriptor.DefaultDatabase is null || string.IsNullOrWhiteSpace(database))
            {
                return ConnectivityErrors.DatabaseNotSelectable;
            }

            profile = profile.ForDatabase(database);
        }

        if (!TryReserve(connectionId))
        {
            return ConnectivityErrors.SessionLimitReached(options.MaxSessionsPerConnection);
        }

        var registered = false;
        TransportLease? route = null;
        try
        {
            var routed = await transport.AcquireAsync(profile, null, cancellationToken).ConfigureAwait(false);
            if (routed.IsFailure)
            {
                LogOpenFailed(logger, connectionId, profile.ConnectorId.Value, routed.Error.Category, routed.Error.Code);
                return routed.IsCancelled ? Error.Cancelled : routed.Error;
            }

            route = routed.Value;
            var opened = await OpenSessionAsync(profile, connector, route, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure)
            {
                LogOpenFailed(logger, connectionId, profile.ConnectorId.Value, opened.Error.Category, opened.Error.Code);
                return opened.Error;
            }

            var session = opened.Value;
            var lease = route;
            if (session is IReconnectableSession reconnectable)
            {
                reconnectable.AttachReconnection((use, token) => ReconnectAsync(profile, lease, use, token));
            }

            var lifetime = new SessionLifetime();
            var handle = new SessionHandle
            {
                Session = session,
                Context = profile.ToContext(),
                Capabilities = connector.CapabilityProvider.GetManifest(profile.ToContext()),
                Connector = connector,
                Lifetime = lifetime,
            };

            lock (_gate)
            {
                if (!_disposed)
                {
                    _sessions.Add(session.Descriptor.SessionId, new Entry(handle, lifetime, database, lease));
                    registered = true;
                }
            }

            if (!registered)
            {
                lifetime.Dispose();
                await session.DisposeAsync().ConfigureAwait(false);
                return Error.Cancelled;
            }

            if (session is not IReconnectableSession)
            {
                // It keeps the local port of the lost tunnel, which another program could now own: it closes.
                var sessionId = session.Descriptor.SessionId;
                lease.Dropped += (_, _) => _ = CloseAsync(sessionId, CancellationToken.None);
            }

            LogOpened(logger, session.Descriptor.SessionId, connectionId, profile.ConnectorId.Value);
            return handle;
        }
        finally
        {
            if (!registered)
            {
                if (route is not null)
                {
                    await route.DisposeAsync().ConfigureAwait(false);
                }

                Release(connectionId);
            }
        }
    }

    public Task<Result<Unit>> CloseAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        Entry? entry;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out entry))
            {
                return Task.FromResult(Result.Failure(ConnectivityErrors.SessionNotFound));
            }

            // A second close joins the first one instead of disposing twice.
            entry.Closing ??= CloseEntryAsync(sessionId, entry);
        }

        // Closing is not abandoned halfway; the caller's token only stops the wait.
        return entry.Closing.WaitAsync(cancellationToken)
            .ContinueWith(
                t => t.IsCanceled ? Result<Unit>.Cancelled() : t.Result,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
    }

    public bool TryGet(SessionId sessionId, [NotNullWhen(true)] out SessionHandle? handle)
    {
        lock (_gate)
        {
            if (_sessions.TryGetValue(sessionId, out var entry) && entry.Closing is null && entry.Handle.Session.IsOpen)
            {
                handle = entry.Handle;
                return true;
            }
        }

        handle = null;
        return false;
    }

    public IReadOnlyCollection<SessionDescriptor> GetActiveSessions()
    {
        lock (_gate)
        {
            return [.. _sessions.Values.Where(e => e.Closing is null).Select(e => e.Handle.Session.Descriptor with { Database = e.Database })];
        }
    }

    public async ValueTask DisposeAsync()
    {
        SessionId[] open;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            open = [.. _sessions.Keys];
        }

        foreach (var sessionId in open)
        {
            await CloseAsync(sessionId, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<Result<IDatabaseSession>> OpenSessionAsync(
        ConnectionProfile profile,
        IDatabaseConnector connector,
        TransportLease route,
        CancellationToken cancellationToken)
    {
        SecretLease? lease = null;
        try
        {
            var acquired = await credentials.AcquireAsync(profile, cancellationToken).ConfigureAwait(false);
            if (acquired.IsFailure)
            {
                return acquired.Error;
            }

            lease = acquired.Value;

            return await connector.ConnectionFactory
                .OpenAsync(route.Apply(ConnectionOptions.FromProfile(profile, lease)), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
        finally
        {
            lease?.Dispose();
        }
    }

    // The secret is read again on every reconnect and released right after: the session never keeps it.
    public async Task<Result<Unit>> WithConnectionOptionsAsync(
        SessionId sessionId, Func<ConnectionOptions, Task<Result<Unit>>> use, CancellationToken cancellationToken)
    {
        Entry? entry;
        lock (_gate)
        {
            _sessions.TryGetValue(sessionId, out entry);
        }

        if (entry is null)
        {
            return ConnectivityErrors.SessionNotFound;
        }

        await using var scope = scopes.CreateAsyncScope();
        var found = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
            .GetAsync(entry.Handle.Context.ConnectionId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.IsCancelled ? Result<Unit>.Cancelled() : found.Error!;
        }

        var profile = found.Value;
        return await ReconnectAsync(
            entry.Database is { } database ? profile.ForDatabase(database) : profile, entry.Route, use, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit>> ReconnectAsync(
        ConnectionProfile profile,
        TransportLease route,
        Func<ConnectionOptions, Task<Result<Unit>>> use,
        CancellationToken cancellationToken)
    {
        var reopened = await route.EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
        if (reopened.IsFailure)
        {
            return reopened.Error;
        }

        var acquired = await credentials.AcquireAsync(await SavedCredentialAsync(profile, cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false);
        if (acquired.IsFailure)
        {
            return acquired.Error;
        }

        using var lease = acquired.Value;
        return await use(route.Apply(ConnectionOptions.FromProfile(profile, lease))).ConfigureAwait(false);
    }

    // The password of the same user at the same address may have been replaced since the session opened (ADR-MDA-069):
    // the session keeps its settings, and reads the secret the connection has now.
    private async Task<ConnectionProfile> SavedCredentialAsync(ConnectionProfile opened, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var found = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
            .GetAsync(opened.Id, cancellationToken).ConfigureAwait(false);
        return found.IsSuccess && found.Value is var saved && saved.Endpoint == opened.Endpoint
            && saved.UserName == opened.UserName && saved.Authentication == opened.Authentication && saved.Route == opened.Route
            ? saved
            : opened;
    }

    private async Task<Result<Unit>> CloseEntryAsync(SessionId sessionId, Entry entry)
    {
        // Leave the lock taken by CloseAsync before doing any work. Never back on the caller's thread: at exit that is the
        // window's, which no longer runs anything, and the process would stay alive for good.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        var connectionId = entry.Handle.Context.ConnectionId;
        try
        {
            if (!await entry.Lifetime.BeginCloseAsync(options.EffectiveCloseTimeout).ConfigureAwait(false))
            {
                LogCloseTimedOut(logger, sessionId, entry.Lifetime.ActiveOperations);
            }

            await entry.Handle.DisposeAsync().ConfigureAwait(false);
            await entry.Route.DisposeAsync().ConfigureAwait(false);
            LogClosed(logger, sessionId, connectionId);
        }
#pragma warning disable CA1031 // A failing driver must not leave the session registered (RNF-MDA-005).
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCloseFailed(logger, ex, sessionId);
        }
        finally
        {
            entry.Lifetime.Dispose();
            lock (_gate)
            {
                _sessions.Remove(sessionId);
            }

            Release(connectionId);
        }

        return Result.Success();
    }

    private bool TryReserve(ConnectionId connectionId)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            var count = _countByConnection.GetValueOrDefault(connectionId);
            if (count >= options.MaxSessionsPerConnection)
            {
                return false;
            }

            _countByConnection[connectionId] = count + 1;
            return true;
        }
    }

    private void Release(ConnectionId connectionId)
    {
        lock (_gate)
        {
            var count = _countByConnection.GetValueOrDefault(connectionId) - 1;
            if (count <= 0)
            {
                _countByConnection.Remove(connectionId);
            }
            else
            {
                _countByConnection[connectionId] = count;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Session {SessionId} opened for connection {ConnectionId} ({ConnectorId})")]
    private static partial void LogOpened(ILogger logger, SessionId sessionId, ConnectionId connectionId, string connectorId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Opening a session for connection {ConnectionId} ({ConnectorId}) failed: {Category} {ErrorCode}")]
    private static partial void LogOpenFailed(
        ILogger logger, ConnectionId connectionId, string connectorId, ErrorCategory category, string errorCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Session {SessionId} of connection {ConnectionId} closed")]
    private static partial void LogClosed(ILogger logger, SessionId sessionId, ConnectionId connectionId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Session {SessionId} closed with {ActiveOperations} operation(s) still running after cancellation")]
    private static partial void LogCloseTimedOut(ILogger logger, SessionId sessionId, int activeOperations);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Disposing session {SessionId} failed")]
    private static partial void LogCloseFailed(ILogger logger, Exception exception, SessionId sessionId);

    private sealed class Entry(SessionHandle handle, SessionLifetime lifetime, string? database, TransportLease route)
    {
        public TransportLease Route { get; } = route;

        public string? Database { get; } = database;

        public SessionHandle Handle { get; } = handle;

        public SessionLifetime Lifetime { get; } = lifetime;

        public Task<Result<Unit>>? Closing { get; set; }
    }
}
