using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>
/// Opens the routes of the connections (ADR-MDA-088). One SSH tunnel serves every use of the same saved profile and route,
/// and closes with the last one. Only a key the user trusted is accepted, and secrets are read again at every opening.
/// </summary>
internal sealed class TunnelManager(
    IServiceScopeFactory scopes,
    IConnectorRegistry connectors,
    ISecretStore secrets,
    ITunnelFactory factory) : IConnectionTransport, IAsyncDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Key, SharedTunnel> _tunnels = [];

    public async Task<Result<TransportLease>> AcquireAsync(
        ConnectionProfile profile, TransportSecrets? typed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Route is not { } route)
        {
            return DirectLease.Instance;
        }

        if (!connectors.TryGet(profile.ConnectorId, out var connector))
        {
            return ConnectivityErrors.ConnectorUnknown(profile.ConnectorId.Value);
        }

        var modes = connector.Descriptor.Network.Modes;
        if (route.Kind == NetworkRouteKind.Socks5)
        {
            return modes.HasFlag(NetworkModes.Socks5)
                ? await SocksAsync(route, typed, cancellationToken).ConfigureAwait(false)
                : ConnectivityErrors.RouteUnsupported;
        }

        var target = connector.ConnectionFactory.TunnelTargetFor(ConnectionOptions.FromProfile(profile, null));
        if (target.IsFailure)
        {
            return target.Error;
        }

        var needed = target.Value is TunnelTarget.Dynamic ? NetworkModes.Socks5 : NetworkModes.SshForward;
        if (!modes.HasFlag(needed))
        {
            return ConnectivityErrors.RouteUnsupported;
        }

        // A form being tested opens its own tunnel: a tunnel already open would hide a wrong password.
        var key = new Key(typed is null ? profile.Id : default, route, target.Value, typed is null ? default : Guid.NewGuid());
        SharedTunnel shared;
        lock (_gate)
        {
            if (!_tunnels.TryGetValue(key, out shared!))
            {
                shared = new SharedTunnel(this, key, profile, typed);
                _tunnels.Add(key, shared);
            }

            shared.Uses++;
        }

        var lease = new SshLease(shared);
        var opened = await shared.EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            await lease.DisposeAsync().ConfigureAwait(false);
            return opened.IsCancelled ? Result<TransportLease>.Cancelled() : opened.Error;
        }

        return lease;
    }

    public async ValueTask DisposeAsync()
    {
        SharedTunnel[] open;
        lock (_gate)
        {
            open = [.. _tunnels.Values];
            _tunnels.Clear();
        }

        foreach (var tunnel in open)
        {
            await tunnel.CloseAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask ReleaseAsync(SharedTunnel shared)
    {
        lock (_gate)
        {
            if (--shared.Uses > 0)
            {
                return;
            }

            _tunnels.Remove(shared.Key);
        }

        await shared.CloseAsync().ConfigureAwait(false);
    }

    private async Task<Result<TransportLease>> SocksAsync(NetworkRoute route, TransportSecrets? typed, CancellationToken cancellationToken)
    {
        var password = await ReadAsync(typed?.Route, route.Secret, cancellationToken).ConfigureAwait(false);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var address = new UriBuilder("socks5", route.Host, route.Port).Uri;
        return new SocksLease(address, route.UserName, password.Value.Lease, password.Value.Owned);
    }

    private async Task<Result<(SecretLease? Lease, bool Owned)>> ReadAsync(
        SecretLease? typed, SecretReference? stored, CancellationToken cancellationToken)
    {
        if (typed is not null || stored is null)
        {
            return (typed, false);
        }

        var acquired = await secrets.AcquireAsync(stored, cancellationToken).ConfigureAwait(false);
        return acquired.IsFailure ? acquired.Error : (acquired.Value, true);
    }

    private sealed record Key(ConnectionId Profile, NetworkRoute Route, TunnelTarget Target, Guid Test);

    private sealed class SharedTunnel(TunnelManager owner, Key key, ConnectionProfile profile, TransportSecrets? typed)
    {
        private readonly SemaphoreSlim _opening = new(1, 1);
        private ISshTunnel? _tunnel;
        private bool _closed;

        public event EventHandler? Dropped;

        public Key Key { get; } = key;

        /// <summary>Uses of the tunnel; changed only under the lock of the manager.</summary>
        public int Uses { get; set; }

        public TunnelManager Owner { get; } = owner;

        public ISshTunnel? Tunnel => _tunnel;

        public async Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _opening.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return Result<Unit>.Cancelled();
            }

            try
            {
                if (_closed)
                {
                    return ConnectivityErrors.TunnelClosed;
                }

                if (_tunnel is { IsConnected: true })
                {
                    return Result.Success();
                }

                await DisposeTunnelAsync().ConfigureAwait(false);
                var opened = await Owner.OpenAsync(profile, Key, typed, cancellationToken).ConfigureAwait(false);
                if (opened.IsFailure)
                {
                    return opened.IsCancelled ? Result<Unit>.Cancelled() : opened.Error;
                }

                _tunnel = opened.Value;
                _tunnel.Dropped += OnDropped;
                return Result.Success();
            }
            finally
            {
                _opening.Release();
            }
        }

        public async ValueTask CloseAsync()
        {
            await _opening.WaitAsync().ConfigureAwait(false);
            try
            {
                _closed = true;
                await DisposeTunnelAsync().ConfigureAwait(false);
            }
            finally
            {
                _opening.Release();
            }
        }

        private async ValueTask DisposeTunnelAsync()
        {
            if (_tunnel is { } tunnel)
            {
                _tunnel = null;
                tunnel.Dropped -= OnDropped;
                await tunnel.DisposeAsync().ConfigureAwait(false);
            }
        }

        private void OnDropped(object? sender, EventArgs e) => Dropped?.Invoke(this, e);
    }

    private async Task<Result<ISshTunnel>> OpenAsync(
        ConnectionProfile opened, Key key, TransportSecrets? typed, CancellationToken cancellationToken)
    {
        var route = key.Route;
        SshKnownHost? known;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // The password of the same server and user may have been replaced since the profile was read (ADR-MDA-069).
            if (typed is null)
            {
                var saved = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
                    .GetAsync(opened.Id, cancellationToken).ConfigureAwait(false);
                if (saved.IsSuccess && saved.Value.Route is { } current && current.WithoutSecrets() == route.WithoutSecrets())
                {
                    route = current;
                }
            }

            var found = await scope.ServiceProvider.GetRequiredService<ISshKnownHostRepository>()
                .GetAsync(route.Host, route.Port, cancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return found.Error;
            }

            known = found.Value;
        }

        if (known is null)
        {
            return ConnectivityErrors.HostKeyUnknown;
        }

        var password = await ReadAsync(typed?.Route, route.Secret, cancellationToken).ConfigureAwait(false);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var proxyPassword = await ReadAsync(typed?.Proxy, route.Proxy?.Secret, cancellationToken).ConfigureAwait(false);
        if (proxyPassword.IsFailure)
        {
            if (password.Value.Owned)
            {
                password.Value.Lease?.Dispose();
            }

            return proxyPassword.Error;
        }

        try
        {
            var proxy = route.Proxy is { } hop
                ? new SshProxyRequest(hop.Kind, hop.Host, hop.Port, hop.UserName, proxyPassword.Value.Lease)
                : null;
            var request = new SshTunnelRequest(
                new SshServer(route.Host, route.Port, proxy, TimeSpan.FromSeconds(opened.ConnectTimeoutSeconds)),
                route.UserName!,
                route.SshAuth,
                route.PrivateKeyPath,
                password.Value.Lease,
                new SshHostKey(known.Algorithm, known.Sha256),
                key.Target);
            return await factory.OpenAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (password.Value.Owned)
            {
                password.Value.Lease?.Dispose();
            }

            if (proxyPassword.Value.Owned)
            {
                proxyPassword.Value.Lease?.Dispose();
            }
        }
    }

    private sealed class DirectLease : TransportLease
    {
        public static DirectLease Instance { get; } = new();

        public override ConnectionOptions Apply(ConnectionOptions options) => options;

        public override Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Result<Unit>>(Result.Success());
    }

    private sealed class SocksLease(Uri address, string? userName, SecretLease? password, bool owned) : TransportLease
    {
        public override ConnectionOptions Apply(ConnectionOptions options) =>
            options with { SocksProxy = address, SocksUserName = userName, SocksSecret = password };

        public override Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Result<Unit>>(Result.Success());

        public override ValueTask DisposeAsync()
        {
            if (owned)
            {
                password?.Dispose();
            }

            return base.DisposeAsync();
        }
    }

    private sealed class SshLease(SharedTunnel shared) : TransportLease
    {
        private bool _released;

        public override event EventHandler? Dropped
        {
            add => shared.Dropped += value;
            remove => shared.Dropped -= value;
        }

        public override System.Net.IPEndPoint? LocalEndpoint =>
            shared.Key.Target is TunnelTarget.Forward ? shared.Tunnel?.LocalEndpoint : null;

        public override ConnectionOptions Apply(ConnectionOptions options)
        {
            var local = shared.Tunnel?.LocalEndpoint ?? throw new InvalidOperationException("The tunnel is not open.");
            return shared.Key.Target is TunnelTarget.Forward
                ? options with { TransportEndpoint = local }
                : options with { SocksProxy = new UriBuilder("socks5", local.Address.ToString(), local.Port).Uri };
        }

        public override Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken) =>
            shared.EnsureOpenAsync(cancellationToken);

        public override async ValueTask DisposeAsync()
        {
            if (!_released)
            {
                _released = true;
                await shared.Owner.ReleaseAsync(shared).ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
