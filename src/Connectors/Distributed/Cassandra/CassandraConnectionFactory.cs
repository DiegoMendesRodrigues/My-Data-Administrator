using System.Diagnostics;
using System.Globalization;
using System.Security.Authentication;
using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Opens Cassandra sessions (ADR-MDA-035). The address is <c>host[:port]</c> (9042), never a URL with a password; several contact
/// points may be separated by commas. TLS follows the profile and the certificate is validated by the system.
/// </summary>
internal sealed class CassandraConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    private const int DefaultPort = 9042;

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var opened = await ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await opened.Value.Cluster.ShutdownAsync().ConfigureAwait(false);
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
            SessionId.New(), options.ConnectionId, new ConnectorId(CassandraConnector.Id), opened.Value.Identity, opened.Value.Version,
            timeProvider.GetUtcNow(), SessionState.Open);
        return new CassandraSession(opened.Value.Cluster, opened.Value.Session, opened.Value.Keyspace, descriptor);
    }

    internal static Result<List<(string Host, int Port)>> ParseContactPoints(string? endpoint)
    {
        var text = endpoint?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return CassandraErrors.EndpointRequired;
        }

        if (text.Contains("://", StringComparison.Ordinal) || text.Contains('@', StringComparison.Ordinal) || text.Contains('/', StringComparison.Ordinal))
        {
            return CassandraErrors.EndpointInvalid;
        }

        var points = new List<(string, int)>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var host = part;
            var port = DefaultPort;
            var colon = part.LastIndexOf(':');
            if (colon >= 0)
            {
                host = part[..colon];
                if (!int.TryParse(part[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
                {
                    return CassandraErrors.EndpointInvalid;
                }
            }

            if (host.Length == 0 || Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                return CassandraErrors.EndpointInvalid;
            }

            points.Add((host, port));
        }

        return points.Count == 0 ? CassandraErrors.EndpointInvalid : points;
    }

    private static async Task<Result<(ICluster Cluster, ISession Session, string Identity, string? Version, string? Keyspace)>> ConnectAsync(
        ConnectionOptions options, CancellationToken cancellationToken)
    {
        var points = ParseContactPoints(options.Endpoint);
        if (points.IsFailure)
        {
            return points.Error;
        }

        string? keyspace = null;
        if (!string.IsNullOrWhiteSpace(options.DatabaseOrCatalog))
        {
            keyspace = options.DatabaseOrCatalog.Trim();
            if (keyspace.Length > 48 || !keyspace.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                return CassandraErrors.KeyspaceInvalid;
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var builder = Cluster.Builder()
            .AddContactPoints(points.Value.Select(p => p.Host))
            .WithPort(points.Value[0].Port)
            .WithApplicationName("MyDataAdministrator")
            .WithSocketOptions(new SocketOptions()
                .SetConnectTimeoutMillis((int)Math.Clamp(options.ConnectTimeout.TotalMilliseconds, 1_000, 120_000))
                .SetReadTimeoutMillis(120_000));
        if (options.RequireTls)
        {
            builder = builder.WithSSL(new SSLOptions(SslProtocols.None, checkCertificateRevocation: false, (_, _, _, errors) => errors == System.Net.Security.SslPolicyErrors.None));
        }

        if (!string.IsNullOrWhiteSpace(options.UserName) && options.Secret is not null)
        {
            builder = builder.WithCredentials(options.UserName.Trim(), new string(options.Secret.Value.Span));
        }

        ICluster? cluster = null;
        try
        {
            cluster = builder.Build();
            var session = await (keyspace is null ? cluster.ConnectAsync() : cluster.ConnectAsync(keyspace)).WaitAsync(cancellationToken).ConfigureAwait(false);
            var local = await session.ExecuteAsync(new SimpleStatement("SELECT release_version FROM system.local")).WaitAsync(cancellationToken).ConfigureAwait(false);
            var version = local.FirstOrDefault()?.GetValue<string>("release_version");
            var identity = string.Join(",", points.Value.Select(p => $"{p.Host}:{p.Port}"));
            return (cluster, session, identity, version, keyspace);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (cluster is not null)
            {
                await cluster.ShutdownAsync().ConfigureAwait(false);
            }

            return CassandraErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
