using System.Diagnostics;
using System.Globalization;
using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Opens Redis connections (ADR-MDA-024). The address is <c>host[:port]</c>, never a URL with a password: the password
/// comes only from the secret lease. TLS follows the profile.
/// </summary>
internal sealed class RedisConnectionFactory(string connectorId, TimeProvider timeProvider) : IConnectionFactory
{
    private const int DefaultPort = 6379;

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var opened = await ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await opened.Value.Multiplexer.DisposeAsync().ConfigureAwait(false);
        return new ConnectionTestInfo(opened.Value.Identity, opened.Value.Version, Stopwatch.GetElapsedTime(started));
    }

    public async Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var opened = await ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var descriptor = new SessionDescriptor(
            SessionId.New(), options.ConnectionId, new ConnectorId(connectorId), opened.Value.Identity, opened.Value.Version,
            timeProvider.GetUtcNow(), SessionState.Open);
        return new RedisSession(opened.Value.Multiplexer, opened.Value.Database, options.ReadOnly, descriptor);
    }

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var endpoint = options.Endpoint?.Trim() ?? string.Empty;
        if (endpoint.Contains(',', StringComparison.Ordinal))
        {
            return ConnectionOptions.RouteNeedsOneServer;
        }

        return HostAddress.TryParse(endpoint, DefaultPort, out var host, out var port)
            ? new TunnelTarget.Forward(host, port)
            : RedisErrors.EndpointInvalid;
    }

    internal static Result<(ConfigurationOptions Configuration, int? Database)> BuildConfiguration(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return RedisErrors.EndpointRequired;
        }

        var configuration = new ConfigurationOptions
        {
            AbortOnConnectFail = true,
            // A command never waits in a queue to be sent after a reconnection: a write would then happen late (ADR-MDA-081).
            BacklogPolicy = BacklogPolicy.FailFast,
            Ssl = options.RequireTls,
            ConnectTimeout = (int)Math.Clamp(options.ConnectTimeout.TotalMilliseconds, 1_000, 120_000),
            SyncTimeout = 30_000,
            AsyncTimeout = 30_000,
            ClientName = "MyDataAdministrator",
            AllowAdmin = true, // The driver gates INFO behind admin mode; no free command exists, and only the key editor writes.
            ConnectRetry = 1,
        };
        var tls = TlsMaterial.Load(options.ProviderOptions);
        if (tls.IsFailure)
        {
            return tls.Error!;
        }

        if (tls.Value.ValidationCallback is { } validate)
        {
            configuration.CertificateValidation += validate;
        }

        if (tls.Value.ClientCertificate is { } client)
        {
            configuration.CertificateSelection += (_, _, _, _, _) => client;
        }

        foreach (var host in endpoint.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!HostAddress.TryParse(host, DefaultPort, out var name, out var port))
            {
                return RedisErrors.EndpointInvalid;
            }

            configuration.EndPoints.Add(new DnsEndPoint(name, port));
        }

        if (configuration.EndPoints.Count == 0)
        {
            return RedisErrors.EndpointInvalid;
        }

        if (options.TransportEndpoint is { } local)
        {
            if (configuration.EndPoints.Count != 1 || configuration.EndPoints[0] is not DnsEndPoint server)
            {
                return ConnectionOptions.RouteNeedsOneServer;
            }

            // The certificate is still checked against the real name of the server.
            configuration.SslHost = server.Host;
            configuration.EndPoints.Clear();
            configuration.EndPoints.Add(local);
        }

        int? database = null;
        // Providers show a service name where Redis only has numbered databases: a name is ignored and the connection uses 0.
        var text = options.DatabaseOrCatalog?.Trim();
        if (!string.IsNullOrEmpty(text) && text.All(char.IsAsciiDigit))
        {
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 255)
            {
                return RedisErrors.DatabaseInvalid;
            }

            database = number;
            configuration.DefaultDatabase = number;
        }

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            configuration.User = options.UserName.Trim();
        }

        if (options.Secret is not null)
        {
            configuration.Password = new string(options.Secret.Value.Span);
        }

        return (configuration, database);
    }

    private static async Task<Result<(IConnectionMultiplexer Multiplexer, string Identity, string? Version, int? Database)>> ConnectAsync(
        ConnectionOptions options, CancellationToken cancellationToken)
    {
        var built = BuildConfiguration(options);
        if (built.IsFailure)
        {
            return built.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        IConnectionMultiplexer? multiplexer = null;
        Task<ConnectionMultiplexer>? connecting = null;
        try
        {
            connecting = ConnectionMultiplexer.ConnectAsync(built.Value.Configuration);
            multiplexer = await connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
            var server = multiplexer.GetServer(multiplexer.GetEndPoints()[0]);
            await server.PingAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            var identity = options.TransportEndpoint is not null
                ? options.Endpoint.Trim()
                : string.Join(",", built.Value.Configuration.EndPoints.Select(e => e is DnsEndPoint d ? $"{d.Host}:{d.Port}" : e.ToString()));
            return (multiplexer, identity, server.Version.ToString(), built.Value.Database);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (multiplexer is not null)
            {
                await multiplexer.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                // The driver takes no token: a connection that is made after the user gave up would stay open and reconnect forever.
                _ = connecting?.ContinueWith(
                    static task =>
                    {
                        if (task.IsCompletedSuccessfully)
                        {
                            task.Result.Dispose();
                        }
                        else
                        {
                            _ = task.Exception;
                        }
                    },
                    CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }

            return RedisErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
