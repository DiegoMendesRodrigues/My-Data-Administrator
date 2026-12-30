using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Opens Couchbase sessions over the two HTTP services of the cluster (ADR-MDA-036): the cluster manager (8091, 18091 with TLS) for
/// buckets, scopes and collections, and the query service (8093, 18093 with TLS) for SQL++. The address is <c>host[:port]</c> of the
/// cluster manager; a different query port goes in the <c>query_port</c> provider option. Never a URL with a password.
/// </summary>
internal sealed class CouchbaseConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    /// <summary>Provider option with the port of the query service.</summary>
    internal const string QueryPortOption = "query_port";

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var opened = await ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        opened.Value.Management.Dispose();
        opened.Value.Query.Dispose();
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
            SessionId.New(), options.ConnectionId, new ConnectorId(CouchbaseConnector.Id), opened.Value.Identity, opened.Value.Version,
            timeProvider.GetUtcNow(), SessionState.Open);
        var bucket = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? null : options.DatabaseOrCatalog.Trim();
        return new CouchbaseSession(opened.Value.Management, opened.Value.Query, bucket, options.ReadOnly, descriptor);
    }

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) => new TunnelTarget.Dynamic();

    internal static Result<(Uri Management, Uri Query)> BuildAddresses(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return CouchbaseErrors.EndpointRequired;
        }

        if (!HostAddress.TryParse(endpoint, options.RequireTls ? 18091 : 8091, out var host, out var managementPort))
        {
            return CouchbaseErrors.EndpointInvalid;
        }

        var queryPort = options.RequireTls ? 18093 : 8093;
        if (options.ProviderOptions is { } provider && provider.TryGetValue(QueryPortOption, out var text)
            && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out queryPort) || queryPort is < 1 or > 65535))
        {
            return CouchbaseErrors.QueryPortInvalid;
        }

        var scheme = options.RequireTls ? "https" : "http";
        return (new UriBuilder(scheme, host, managementPort).Uri, new UriBuilder(scheme, host, queryPort).Uri);
    }

    private static async Task<Result<(HttpClient Management, HttpClient Query, string Identity, string? Version)>> ConnectAsync(
        ConnectionOptions options, CancellationToken cancellationToken)
    {
        var addresses = BuildAddresses(options);
        if (addresses.IsFailure)
        {
            return addresses.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        AuthenticationHeaderValue? authorization = null;
        if (!string.IsNullOrWhiteSpace(options.UserName) && options.Secret is not null)
        {
            authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(options.UserName.Trim() + ":" + new string(options.Secret.Value.Span))));
        }

        var tls = TlsMaterial.Load(options.ProviderOptions);
        if (tls.IsFailure)
        {
            return tls.Error!;
        }

        HttpClient Create(Uri address)
        {
            // A redirect would send a write a second time, or somewhere else.
            var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
            if (SocksRoute.Proxy(options) is { } proxy)
            {
                handler.Proxy = proxy;
            }

            handler.SslOptions.RemoteCertificateValidationCallback = tls.Value.ValidationCallback;
            if (tls.Value.ClientCertificate is { } certificate)
            {
                handler.SslOptions.ClientCertificates = [certificate];
            }

            var client = new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.Authorization = authorization;
            return client;
        }

        var management = Create(addresses.Value.Management);
        var query = Create(addresses.Value.Query);
        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(options.ConnectTimeout);
            var pools = await CouchbaseHttp.GetAsync(management, "pools", connectTimeout.Token).ConfigureAwait(false);
            if (pools.IsFailure)
            {
                management.Dispose();
                query.Dispose();
                return cancellationToken.IsCancellationRequested ? Error.Cancelled : pools.Error!;
            }

            using (pools.Value)
            {
                if (pools.Value.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                    || !pools.Value.RootElement.TryGetProperty("implementationVersion", out var version))
                {
                    management.Dispose();
                    query.Dispose();
                    return new Error("couchbase.not_couchbase", "The address answered, but it does not look like a Couchbase cluster manager.", ErrorCategory.Provider);
                }

                return (management, query, addresses.Value.Management.Authority, version.GetString());
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            management.Dispose();
            query.Dispose();
            return CouchbaseErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
