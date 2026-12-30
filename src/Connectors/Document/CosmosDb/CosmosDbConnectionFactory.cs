using System.Diagnostics;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Opens Cosmos DB sessions for the NoSQL (SQL) API (ADR-MDA-038). The address is <c>host[:port]</c> of the account
/// (<c>myaccount.documents.azure.com</c>, <c>localhost:8081</c> for the emulator), always over HTTPS with the certificate validated; the
/// password is the account key (in the vault). The client is forced to Gateway mode, which is plain HTTPS and needs no native component
/// (the native query library of the SDK is only used by the direct mode on Windows). The <c>insecure_tls</c> provider option, accepted only
/// for localhost, trusts the self-signed certificate of the emulator.
/// </summary>
internal sealed class CosmosDbConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    /// <summary>Provider option that trusts the self-signed certificate of the emulator (localhost only).</summary>
    internal const string InsecureTlsOption = "insecure_tls";

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var client = CreateClient(options);
        if (client.IsFailure)
        {
            return client.Error;
        }

        using (client.Value)
        {
            var check = await CheckAsync(client.Value, options.DatabaseOrCatalog, cancellationToken).ConfigureAwait(false);
            return check.IsFailure
                ? check.IsCancelled ? Result<ConnectionTestInfo>.Cancelled() : check.Error!
                : new ConnectionTestInfo(options.Endpoint.Trim(), "Cosmos DB (NoSQL API)", Stopwatch.GetElapsedTime(started));
        }
    }

    public async Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var client = CreateClient(options);
        if (client.IsFailure)
        {
            return client.Error;
        }

        var check = await CheckAsync(client.Value, options.DatabaseOrCatalog, cancellationToken).ConfigureAwait(false);
        if (check.IsFailure)
        {
            client.Value.Dispose();
            return check.IsCancelled ? Result<IDatabaseSession>.Cancelled() : check.Error!;
        }

        var descriptor = new SessionDescriptor(
            SessionId.New(), options.ConnectionId, new ConnectorId(CosmosDbConnector.Id), options.Endpoint.Trim(), "Cosmos DB (NoSQL API)",
            timeProvider.GetUtcNow(), SessionState.Open);
        var database = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? null : options.DatabaseOrCatalog.Trim();
        return new CosmosDbSession(client.Value, database, options.ReadOnly, descriptor);
    }

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) => new TunnelTarget.Dynamic();

    /// <summary>The HTTPS address of the account.</summary>
    internal static Result<Uri> BuildAddress(string? endpoint)
    {
        var text = endpoint?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return CosmosDbErrors.EndpointRequired;
        }

        return HostAddress.TryParse(text, 443, out var host, out var port) ? new UriBuilder("https", host, port).Uri : CosmosDbErrors.EndpointInvalid;
    }

    internal static Result<CosmosClient> CreateClient(ConnectionOptions options)
    {
        var address = BuildAddress(options.Endpoint);
        if (address.IsFailure)
        {
            return address.Error;
        }

        if (options.Secret is not { Value.Length: > 0 })
        {
            return CosmosDbErrors.KeyRequired;
        }

        var clientOptions = new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            ApplicationName = "MyDataAdministrator",
            RequestTimeout = TimeSpan.FromSeconds(Math.Max(5, options.ConnectTimeout.TotalSeconds)),
            MaxRetryAttemptsOnRateLimitedRequests = 1,
        };
        if (options.ProviderOptions is { } provider && provider.TryGetValue(InsecureTlsOption, out var insecure) && bool.TryParse(insecure, out var trust) && trust)
        {
            if (!address.Value.IsLoopback)
            {
                return CosmosDbErrors.InsecureOnlyLocal;
            }

            var direct = SocksRoute.Proxy(options);
            clientOptions.HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
                Proxy = direct,
            });
        }
        else if (SocksRoute.Proxy(options) is { } proxy)
        {
            clientOptions.WebProxy = proxy;
        }

        return new CosmosClient(address.Value.ToString(), new string(options.Secret.Value.Span), clientOptions);
    }

    private static async Task<Result<Unit>> CheckAsync(CosmosClient client, string? database, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(database))
            {
                await client.ReadAccountAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await client.GetDatabase(database.Trim()).ReadAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
