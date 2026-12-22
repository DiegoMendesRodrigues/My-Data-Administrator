using System.Diagnostics;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Opens DynamoDB sessions (ADR-MDA-037). The address is an AWS region name (<c>sa-east-1</c>) or <c>host:port</c> of DynamoDB Local
/// (plain HTTP, or HTTPS when the profile requires TLS and the address is not this machine; the region is then the <c>region</c> provider option, default <c>us-east-1</c>). User and password are the access key ID
/// and the secret access key (the secret in the vault); with both empty the credentials of the environment (profile, variables, role)
/// are used. The connector never stores or logs a key, and the check of the connection lists one table.
/// </summary>
internal sealed class DynamoDbConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    /// <summary>Provider option with the region used when the address is a host:port.</summary>
    internal const string RegionOption = "region";

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var client = CreateClient(options);
        if (client.IsFailure)
        {
            return client.Error;
        }

        using (client.Value.Client)
        {
            var check = await CheckAsync(client.Value.Client, cancellationToken).ConfigureAwait(false);
            return check.IsFailure
                ? check.IsCancelled ? Result<ConnectionTestInfo>.Cancelled() : check.Error!
                : new ConnectionTestInfo(client.Value.Identity, "DynamoDB", Stopwatch.GetElapsedTime(started));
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

        var check = await CheckAsync(client.Value.Client, cancellationToken).ConfigureAwait(false);
        if (check.IsFailure)
        {
            client.Value.Client.Dispose();
            return check.IsCancelled ? Result<IDatabaseSession>.Cancelled() : check.Error!;
        }

        var descriptor = new SessionDescriptor(
            SessionId.New(), options.ConnectionId, new ConnectorId(DynamoDbConnector.Id), client.Value.Identity, "DynamoDB",
            timeProvider.GetUtcNow(), SessionState.Open);
        return new DynamoDbSession(client.Value.Client, descriptor);
    }

    /// <summary>Region name of the address, or the host and port of a local endpoint.</summary>
    internal static Result<(string? Region, Uri? ServiceUrl)> ParseAddress(string? endpoint, IReadOnlyDictionary<string, string>? providerOptions, bool requireTls = false)
    {
        var text = endpoint?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return DynamoDbErrors.EndpointRequired;
        }

        if (text.Contains("://", StringComparison.Ordinal) || text.Contains('@', StringComparison.Ordinal) || text.Contains('/', StringComparison.Ordinal))
        {
            return DynamoDbErrors.EndpointInvalid;
        }

        if (!text.Contains(':', StringComparison.Ordinal) && !text.Contains('.', StringComparison.Ordinal) && !text.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') ? (text, null) : DynamoDbErrors.EndpointInvalid;
        }

        var host = text;
        var port = 8000;
        var colon = text.LastIndexOf(':');
        if (colon >= 0)
        {
            host = text[..colon];
            if (!int.TryParse(text[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
            {
                return DynamoDbErrors.EndpointInvalid;
            }
        }

        if (host.Length == 0 || Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            return DynamoDbErrors.EndpointInvalid;
        }

        var region = providerOptions is not null && providerOptions.TryGetValue(RegionOption, out var configured) && !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim()
            : "us-east-1";
        var url = new UriBuilder("http", host, port).Uri;
        return (region, requireTls && !url.IsLoopback ? new UriBuilder("https", host, port).Uri : url);
    }

    private static Result<(AmazonDynamoDBClient Client, string Identity)> CreateClient(ConnectionOptions options)
    {
        var address = ParseAddress(options.Endpoint, options.ProviderOptions, options.RequireTls);
        if (address.IsFailure)
        {
            return address.Error;
        }

        var hasUser = !string.IsNullOrWhiteSpace(options.UserName);
        var hasSecret = options.Secret is { Value.Length: > 0 };
        if (hasUser != hasSecret)
        {
            return DynamoDbErrors.KeyIncomplete;
        }

        var config = new AmazonDynamoDBConfig { Timeout = TimeSpan.FromSeconds(Math.Max(5, options.ConnectTimeout.TotalSeconds)), MaxErrorRetry = 1 };
        if (address.Value.ServiceUrl is { } url)
        {
            config.ServiceURL = url.ToString();
            config.AuthenticationRegion = address.Value.Region;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(address.Value.Region);
        }

        // Without a key the client resolves the credentials of the environment (variables, profile, role); DynamoDB Local takes any.
        AmazonDynamoDBClient client = hasUser
            ? new AmazonDynamoDBClient(new BasicAWSCredentials(options.UserName!.Trim(), new string(options.Secret!.Value.Span)), config)
            : address.Value.ServiceUrl is not null
                ? new AmazonDynamoDBClient(new BasicAWSCredentials("local", "local"), config)
                : new AmazonDynamoDBClient(config);
        return (client, address.Value.ServiceUrl?.Authority ?? address.Value.Region!);
    }

    private static async Task<Result<Unit>> CheckAsync(AmazonDynamoDBClient client, CancellationToken cancellationToken)
    {
        try
        {
            await client.ListTablesAsync(new Amazon.DynamoDBv2.Model.ListTablesRequest { Limit = 1 }, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DynamoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }
}
