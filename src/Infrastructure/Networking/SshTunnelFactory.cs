using System.Net;
using System.Net.Sockets;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace MyDataAdministrator.Infrastructure.Networking;

/// <summary>
/// SSH tunnels with SSH.NET (ADR-MDA-088): the local end listens on 127.0.0.1 only, weak algorithms are off and only the
/// expected server key is accepted. Error messages never carry the address, the user or the text of the library exception.
/// </summary>
internal sealed class SshTunnelFactory : ITunnelFactory
{
    private const string Loopback = "127.0.0.1";

    /// <summary>Weak algorithms removed from the library defaults; host certificates are not supported.</summary>
    private static readonly string[] WeakKeyExchange =
    [
        "diffie-hellman-group1-sha1", "diffie-hellman-group14-sha1", "diffie-hellman-group-exchange-sha1",
    ];

    private static readonly string[] WeakHostKey = ["ssh-rsa", "ssh-dss"];

    private static readonly string[] WeakCiphers = ["3des-cbc"];

    public async Task<Result<ISshTunnel>> OpenAsync(SshTunnelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var authentication = Authentication(request);
        if (authentication.IsFailure)
        {
            return authentication.Error;
        }

        SshClient? client = null;
        var keyMismatch = false;
        try
        {
            var info = BuildConnectionInfo(request.Server, request.UserName, authentication.Value.Method);
            client = new SshClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
            client.HostKeyReceived += (_, e) =>
            {
                e.CanTrust = string.Equals(e.HostKeyName, request.ExpectedHostKey.Algorithm, StringComparison.Ordinal)
                    && string.Equals(e.FingerPrintSHA256, request.ExpectedHostKey.Sha256, StringComparison.Ordinal);
                keyMismatch = !e.CanTrust;
            };

            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

            var tunnel = new SshTunnel(client, request.Target);
            client = null;
            return tunnel;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
#pragma warning disable CA1031 // Every library failure becomes a safe error code.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return keyMismatch ? SshErrors.HostKeyChanged : SshErrors.From(ex);
        }
        finally
        {
            client?.Dispose();
            authentication.Value.Dispose();
        }
    }

    public async Task<Result<SshHostKey>> ProbeHostKeyAsync(SshServer server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);

        SshHostKey? seen = null;
        try
        {
            using var none = new NoneAuthenticationMethod("probe");
            using var client = new SshClient(BuildConnectionInfo(server, "probe", none));
            client.HostKeyReceived += (_, e) =>
            {
                seen = new SshHostKey(e.HostKeyName, e.FingerPrintSHA256);

                // Never authenticate to a server whose key was not confirmed.
                e.CanTrust = false;
            };
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
#pragma warning disable CA1031 // The refusal above ends the connection with an exception.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (seen is null)
            {
                return SshErrors.From(ex);
            }
        }

        return seen is null ? SshErrors.ConnectFailed : seen;
    }

    internal static ConnectionInfo BuildConnectionInfo(SshServer server, string userName, AuthenticationMethod method)
    {
        var info = server.Proxy is { } proxy
            ? new ConnectionInfo(
                server.Host, server.Port, userName, ToProxyType(proxy.Kind), proxy.Host, proxy.Port, proxy.UserName ?? string.Empty,
                proxy.Secret is null ? string.Empty : new string(proxy.Secret.Value.Span), method)
            : new ConnectionInfo(server.Host, server.Port, userName, method);
        info.Timeout = server.ConnectTimeout;

        foreach (var name in info.KeyExchangeAlgorithms.Keys.Where(k => WeakKeyExchange.Contains(k)).ToArray())
        {
            info.KeyExchangeAlgorithms.Remove(name);
        }

        foreach (var name in info.HostKeyAlgorithms.Keys
            .Where(k => WeakHostKey.Contains(k) || k.Contains("-cert-", StringComparison.Ordinal)).ToArray())
        {
            info.HostKeyAlgorithms.Remove(name);
        }

        foreach (var name in info.Encryptions.Keys.Where(k => WeakCiphers.Contains(k)).ToArray())
        {
            info.Encryptions.Remove(name);
        }

        return info;
    }

    private static ProxyTypes ToProxyType(ProxyHopKind kind) => kind switch
    {
        ProxyHopKind.Socks4 => ProxyTypes.Socks4,
        ProxyHopKind.Socks5 => ProxyTypes.Socks5,
        _ => ProxyTypes.Http,
    };

    private static Result<Credential> Authentication(SshTunnelRequest request)
    {
        if (request.Authentication == SshAuthKind.Password)
        {
            if (request.Secret is null)
            {
                return SshErrors.PasswordRequired;
            }

            var secret = request.Secret.Value.ToArray();
            var bytes = Encoding.UTF8.GetBytes(secret);
            Array.Clear(secret);
            return new Credential(new PasswordAuthenticationMethod(request.UserName, bytes), bytes, null);
        }

        var path = request.PrivateKeyPath;
        if (path is null || !File.Exists(path))
        {
            return SshErrors.KeyFileInvalid;
        }

        if (!OperatingSystem.IsWindows()
            && (File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
        {
            return SshErrors.KeyFileExposed;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var key = request.Secret is null
                ? new PrivateKeyFile(stream)
                : new PrivateKeyFile(stream, new string(request.Secret.Value.Span));
            return new Credential(new PrivateKeyAuthenticationMethod(request.UserName, key), null, key);
        }
        catch (SshPassPhraseNullOrEmptyException)
        {
            return SshErrors.PassphraseInvalid;
        }
#pragma warning disable CA1031 // A wrong passphrase surfaces as different exception types per key format.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return request.Secret is null ? SshErrors.KeyFileInvalid : SshErrors.PassphraseInvalid;
        }
    }

    // The password bytes and the loaded key live only while authenticating.
    private sealed class Credential(AuthenticationMethod method, byte[]? password, PrivateKeyFile? key) : IDisposable
    {
        public AuthenticationMethod Method { get; } = method;

        public void Dispose()
        {
            (Method as IDisposable)?.Dispose();
            key?.Dispose();
            if (password is not null)
            {
                Array.Clear(password);
            }
        }
    }

    private sealed class SshTunnel : ISshTunnel
    {
        private readonly SshClient _client;
        private readonly ForwardedPort _port;
        private int _dropped;
        private bool _disposed;

        public SshTunnel(SshClient client, TunnelTarget target)
        {
            _client = client;
            ForwardedPort port = target is TunnelTarget.Forward forward
                ? new ForwardedPortLocal(Loopback, 0, forward.Host, (uint)forward.Port)
                : new ForwardedPortDynamic(Loopback, 0);
            client.AddForwardedPort(port);
            port.Start();
            _port = port;

            var bound = port is ForwardedPortLocal local ? local.BoundPort : ((ForwardedPortDynamic)port).BoundPort;
            LocalEndpoint = new IPEndPoint(IPAddress.Loopback, (int)bound);
            client.ErrorOccurred += OnError;
        }

        public event EventHandler? Dropped;

        public IPEndPoint LocalEndpoint { get; }

        public bool IsConnected => !_disposed && _client.IsConnected;

        public ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                _client.ErrorOccurred -= OnError;
                try
                {
                    _port.Stop();
                }
#pragma warning disable CA1031 // Closing a broken tunnel must not fail.
                catch (Exception ex) when (ex is SshException or SocketException or ObjectDisposedException or InvalidOperationException)
#pragma warning restore CA1031
                {
                }

                _port.Dispose();
                _client.Dispose();
            }

            return ValueTask.CompletedTask;
        }

        // Breaks the connection as a network failure would (integration tests only).
        internal void Abort()
        {
            _client.Disconnect();
            OnError(this, EventArgs.Empty);
        }

        private void OnError(object? sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _dropped, 1) == 0)
            {
                Dropped?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
