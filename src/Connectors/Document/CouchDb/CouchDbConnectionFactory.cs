using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Opens CouchDB sessions (ADR-MDA-034). The address is <c>host[:port]</c> (5984), never a URL with a password; the scheme is
/// <c>https</c> when the profile requires TLS, with the certificate validated by the system.
/// </summary>
internal sealed class CouchDbConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    private const int DefaultPort = 5984;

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
            SessionId.New(), options.ConnectionId, new ConnectorId(CouchDbConnector.Id), opened.Value.Identity, opened.Value.Version,
            timeProvider.GetUtcNow(), SessionState.Open);
        var database = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? null : options.DatabaseOrCatalog.Trim();
        return new CouchDbSession(opened.Value.Client, database, options.ReadOnly, descriptor);
    }

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) => new TunnelTarget.Dynamic();

    internal static Result<Uri> BuildAddress(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return CouchDbErrors.EndpointRequired;
        }

        if (!HostAddress.TryParse(endpoint, DefaultPort, out var host, out var port))
        {
            return CouchDbErrors.EndpointInvalid;
        }

        return new UriBuilder(options.RequireTls ? "https" : "http", host, port).Uri;
    }

    private static async Task<Result<(HttpClient Client, string Identity, string? Version)>> ConnectAsync(
        ConnectionOptions options, CancellationToken cancellationToken)
    {
        var address = BuildAddress(options);
        if (address.IsFailure)
        {
            return address.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var tls = TlsMaterial.Load(options.ProviderOptions);
        if (tls.IsFailure)
        {
            return tls.Error!;
        }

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

        var client = new HttpClient(handler)
        {
            BaseAddress = address.Value,
            Timeout = TimeSpan.FromMinutes(5),
        };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var hasCredentials = !string.IsNullOrWhiteSpace(options.UserName) && options.Secret is not null;
        if (hasCredentials)
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(options.UserName!.Trim() + ":" + new string(options.Secret!.Value.Span)));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(options.ConnectTimeout);
            var welcome = await CouchDbHttp.GetAsync(client, "/", connectTimeout.Token).ConfigureAwait(false);
            if (welcome.IsFailure)
            {
                client.Dispose();
                return cancellationToken.IsCancellationRequested ? Error.Cancelled : welcome.Error!;
            }

            using (welcome.Value)
            {
                var version = welcome.Value.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
                if (!welcome.Value.RootElement.TryGetProperty("couchdb", out _))
                {
                    client.Dispose();
                    return new Error("couchdb.not_couchdb", "The address answered, but it does not look like a CouchDB server.", ErrorCategory.Provider);
                }

                // "/" answers without credentials, so the user is checked with the session document, which names the user it recognized.
                if (hasCredentials)
                {
                    var session = await CouchDbHttp.GetAsync(client, "/_session", connectTimeout.Token).ConfigureAwait(false);
                    if (session.IsFailure)
                    {
                        client.Dispose();
                        return session.Error!;
                    }

                    using (session.Value)
                    {
                        if (!session.Value.RootElement.TryGetProperty("userCtx", out var context)
                            || !context.TryGetProperty("name", out var name) || name.ValueKind != System.Text.Json.JsonValueKind.String)
                        {
                            client.Dispose();
                            return CouchDbErrors.AuthenticationFailed;
                        }
                    }
                }

                return (client, address.Value.Authority, version);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            client.Dispose();
            return CouchDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
