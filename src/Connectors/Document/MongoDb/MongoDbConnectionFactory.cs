using System.Diagnostics;
using MongoDB.Driver;
using MongoDB.Driver.Core.Connections;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Opens MongoDB clients (ADR-MDA-023). The address is <c>host[:port]</c> or a <c>mongodb://</c>/<c>mongodb+srv://</c> address
/// <b>without</b> credentials: the user comes from the profile and the password only from the secret lease. TLS follows the profile.
/// </summary>
internal sealed class MongoDbConnectionFactory(string connectorId, TimeProvider timeProvider) : IConnectionFactory
{
    private const int DefaultPort = 27017;

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var opened = await ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        opened.Value.Client.Dispose();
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
            SessionId.New(),
            options.ConnectionId,
            new ConnectorId(connectorId),
            opened.Value.Identity,
            opened.Value.Version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        var database = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? null : options.DatabaseOrCatalog.Trim();
        return new MongoDbSession(opened.Value.Client, database, options.ReadOnly, descriptor);
    }

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) => new TunnelTarget.Dynamic();

    internal static Result<MongoClientSettings> BuildSettings(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return MongoDbErrors.EndpointRequired;
        }

        endpoint = AsAtlasAddress(endpoint);
        if (options.SocksProxy is not null && endpoint.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
        {
            // The DNS lookup of the servers would happen on this computer, outside the tunnel.
            return Error.Unsupported("connection.route_srv_unsupported", "An mongodb+srv address cannot go through a tunnel; list the servers.");
        }

        MongoClientSettings settings;
        try
        {
            if (endpoint.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase)
                || endpoint.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
            {
                var url = new MongoUrl(endpoint);
                if (url.Username is not null || url.Password is not null)
                {
                    return MongoDbErrors.CredentialsInEndpoint;
                }

                settings = MongoClientSettings.FromUrl(url);
            }
            else
            {
                if (endpoint.Contains('@', StringComparison.Ordinal))
                {
                    return MongoDbErrors.CredentialsInEndpoint;
                }

                var hosts = endpoint.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (hosts.Length == 0)
                {
                    return MongoDbErrors.EndpointInvalid;
                }

                settings = new MongoClientSettings
                {
                    Servers = [.. hosts.Select(h => MongoServerAddress.Parse(h.Contains(':', StringComparison.Ordinal) ? h : $"{h}:{DefaultPort}"))],
                };
            }
        }
        catch (Exception ex) when (ex is FormatException or MongoConfigurationException or ArgumentException)
        {
            return MongoDbErrors.EndpointInvalid;
        }

        var user = options.UserName?.Trim();
        if (!string.IsNullOrEmpty(user))
        {
            if (options.Secret is null)
            {
                return Error.Validation("mongodb.password_required", "Enter the password of the user.");
            }

            var authSource = settings.Credential?.Source ?? "admin";
            settings.Credential = MongoCredential.CreateCredential(authSource, user, new string(options.Secret.Value.Span));
        }

        // An option of the address ("tls=true", "tlsInsecure=true") may ask for TLS but never weaken what the profile requires.
        settings.UseTls |= options.RequireTls;
        settings.AllowInsecureTls &= !options.RequireTls;
        if (options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) == TlsModes.Disable)
        {
            settings.UseTls = false;
        }

        var tls = TlsMaterial.Load(options.ProviderOptions);
        if (tls.IsFailure)
        {
            return tls.Error!;
        }

        if (tls.Value.ValidationCallback is not null || tls.Value.ClientCertificate is not null)
        {
            var ssl = settings.SslSettings?.Clone() ?? new SslSettings();
            ssl.ServerCertificateValidationCallback = tls.Value.ValidationCallback;
            if (tls.Value.ClientCertificate is { } client)
            {
                ssl.ClientCertificates = [client];
            }

            settings.SslSettings = ssl;
        }

        if (options.SocksProxy is { } socks)
        {
            settings.Socks5ProxySettings = options.SocksUserName is { } proxyUser
                ? new Socks5ProxySettings(socks.Host, socks.Port, Socks5AuthenticationSettings.UsernamePassword(
                    proxyUser, options.SocksSecret is { IsDisposed: false } proxySecret ? new string(proxySecret.Value.Span) : string.Empty))
                : new Socks5ProxySettings(socks.Host, socks.Port);
        }

        // A write is sent once: after a lost connection the result is unknown and the user reads again (ADR-MDA-080).
        settings.RetryWrites = false;
        settings.ConnectTimeout = options.ConnectTimeout;
        settings.ServerSelectionTimeout = options.ConnectTimeout;
        settings.ApplicationName = "MyDataAdministrator";
        return settings;
    }

    /// <summary>
    /// A MongoDB Atlas cluster name (<c>cluster.xxxx.mongodb.net</c>) is not a server: its servers and TLS come from the SRV
    /// records of the name, so it is read as <c>mongodb+srv://</c>. Anything else is returned as it is.
    /// </summary>
    internal static string AsAtlasAddress(string endpoint)
    {
        var defaultPort = $":{DefaultPort}";
        var host = endpoint.EndsWith(defaultPort, StringComparison.Ordinal) ? endpoint[..^defaultPort.Length] : endpoint;
        return host.EndsWith(".mongodb.net", StringComparison.OrdinalIgnoreCase)
            && host.IndexOfAny([':', ',', '/', '@']) < 0
            && !host.Contains("-shard-", StringComparison.OrdinalIgnoreCase)
                ? "mongodb+srv://" + host
                : endpoint;
    }

    // MongoServerAddress.ToString() no longer says where the server is (driver 3.14.1).
    internal static string ServerName(MongoServerAddress server) => $"{server.Host}:{server.Port}";

    private static async Task<Result<(IMongoClient Client, string Identity, string? Version)>> ConnectAsync(
        ConnectionOptions options, CancellationToken cancellationToken)
    {
        var settings = BuildSettings(options);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var client = new MongoClient(settings.Value);
        try
        {
            var info = await MongoDbReadCommands.BuildInfoAsync(client, cancellationToken).ConfigureAwait(false);
            var version = info.TryGetValue("version", out var v) && v.IsString ? v.AsString : null;
            var identity = string.Join(',', settings.Value.Servers.Select(ServerName));
            return (client, identity, version);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            client.Dispose();
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
