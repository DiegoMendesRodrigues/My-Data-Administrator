using System.Diagnostics;
using System.Globalization;
using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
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
        return new RedisSession(opened.Value.Multiplexer, opened.Value.Database, descriptor);
    }

    internal static Result<(ConfigurationOptions Configuration, int? Database)> BuildConfiguration(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return RedisErrors.EndpointRequired;
        }

        if (endpoint.Contains("://", StringComparison.Ordinal) || endpoint.Contains('@', StringComparison.Ordinal))
        {
            return RedisErrors.EndpointInvalid;
        }

        var configuration = new ConfigurationOptions
        {
            AbortOnConnectFail = true,
            Ssl = options.RequireTls,
            ConnectTimeout = (int)Math.Clamp(options.ConnectTimeout.TotalMilliseconds, 1_000, 120_000),
            SyncTimeout = 30_000,
            AsyncTimeout = 30_000,
            ClientName = "MyDataAdministrator",
            AllowAdmin = true, // The driver gates INFO behind admin mode; the connector only ever sends scan, read and info (KeyValueCommand).
            ConnectRetry = 1,
        };
        foreach (var host in endpoint.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var port = DefaultPort;
            var name = host;
            var colon = host.LastIndexOf(':');
            if (colon >= 0)
            {
                name = host[..colon];
                if (!int.TryParse(host[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
                {
                    return RedisErrors.EndpointInvalid;
                }
            }

            if (name.Length == 0)
            {
                return RedisErrors.EndpointInvalid;
            }

            configuration.EndPoints.Add(new DnsEndPoint(name, port));
        }

        if (configuration.EndPoints.Count == 0)
        {
            return RedisErrors.EndpointInvalid;
        }

        int? database = null;
        if (!string.IsNullOrWhiteSpace(options.DatabaseOrCatalog))
        {
            if (!int.TryParse(options.DatabaseOrCatalog.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 255)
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
            var identity = string.Join(",", built.Value.Configuration.EndPoints.Select(e => e is DnsEndPoint d ? $"{d.Host}:{d.Port}" : e.ToString()));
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
