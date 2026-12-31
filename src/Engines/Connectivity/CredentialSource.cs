using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>
/// Gives a profile its credential (ADR-MDA-031): the stored password from the secret store, or, for a cloud identity, a token
/// issued by the provider of the connector. The token exists only in the returned lease; nothing is stored or logged.
/// </summary>
internal sealed class CredentialSource(ISecretStore secrets, IEnumerable<IAccessTokenProvider> providers) : ICredentialSource
{
    /// <summary>Identity provider, service and default port of each connector that accepts a cloud identity.</summary>
    private static readonly Dictionary<string, (string Kind, string Service, int Port)> Identities = new(StringComparer.Ordinal)
    {
        ["aurora-postgresql"] = (AccessTokenKinds.AwsIam, "rds", 5432),
        ["aurora-mysql"] = (AccessTokenKinds.AwsIam, "rds", 3306),
        ["aurora-dsql"] = (AccessTokenKinds.AwsIam, "dsql", 5432),
        ["alloydb"] = (AccessTokenKinds.GoogleIam, "cloudsql", 5432),
        ["cloudsql-postgresql"] = (AccessTokenKinds.GoogleIam, "cloudsql", 5432),
        ["cloudsql-mysql"] = (AccessTokenKinds.GoogleIam, "cloudsql", 3306),
        ["azure-sql"] = (AccessTokenKinds.AzureEntra, "sql", 1433),
        ["azure-sql-mi"] = (AccessTokenKinds.AzureEntra, "sql", 1433),
    };

    /// <summary>
    /// The domains where the services of a provider answer. A token of Microsoft or Google is not tied to a server: whoever receives
    /// it can use it, so it goes nowhere else. The AWS token is signed for one host, port and user, and is worth nothing at another.
    /// </summary>
    private static readonly Dictionary<string, string[]> Domains = new(StringComparer.Ordinal)
    {
        [AccessTokenKinds.AzureEntra] =
        [
            ".database.windows.net", ".database.usgovcloudapi.net", ".database.chinacloudapi.cn", ".sql.azuresynapse.net",
            ".database.fabric.microsoft.com", ".datawarehouse.fabric.microsoft.com",
        ],
        [AccessTokenKinds.GoogleIam] = [".sql.goog", ".sql-psa.goog", ".sql-psc.goog", ".alloydb.goog", ".alloydb-psc.goog"],
    };

    internal static bool IsServiceHost(string kind, string host)
    {
        if (!Domains.TryGetValue(kind, out var domains))
        {
            return true;
        }

        // Only the characters of a DNS name: a driver could read anything else as another server ("evil.example\x.database.windows.net").
        var name = host.EndsWith('.') ? host[..^1] : host;
        return name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')
            && domains.Any(d => name.Length > d.Length && name.EndsWith(d, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<Result<SecretLease?>> AcquireAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Authentication is AuthenticationKind.ExternalIdentity or AuthenticationKind.Token)
        {
            return await AcquireTokenAsync(profile, cancellationToken).ConfigureAwait(false);
        }

        if (profile.Secret is null)
        {
            return Result<SecretLease?>.Success(null);
        }

        var acquired = await secrets.AcquireAsync(profile.Secret, cancellationToken).ConfigureAwait(false);
        return acquired.IsFailure ? acquired.Error : Result<SecretLease?>.Success(acquired.Value);
    }

    private async Task<Result<SecretLease?>> AcquireTokenAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (!Identities.TryGetValue(profile.ConnectorId.Value, out var identity))
        {
            return Error.Unsupported("connection.identity_unsupported", $"The connector '{profile.ConnectorId.Value}' has no cloud identity.");
        }

        var provider = providers.FirstOrDefault(p => p.Kind == identity.Kind);
        if (provider is null)
        {
            return new Error(
                "connection.identity_provider_missing", $"No adapter for the identity provider '{identity.Kind}' is installed.", ErrorCategory.Dependency);
        }

        if (!TrySplit(profile.Endpoint, identity.Port, out var host, out var port))
        {
            return Error.Validation("connection.endpoint_invalid", "The server address is not valid (host or host:port).");
        }

        if (!IsServiceHost(identity.Kind, host))
        {
            return Error.Validation(
                "connection.identity_host_refused",
                "The access token is sent only to the official addresses of the cloud service: use the DNS name the provider gives to the server, not an IP address or a name of your own.");
        }

        var issued = await provider
            .AcquireAsync(new AccessTokenRequest(identity.Service, host, port, profile.UserName, profile.ProviderOptions), cancellationToken)
            .ConfigureAwait(false);
        return issued.IsFailure ? issued.Error : Result<SecretLease?>.Success(issued.Value);
    }

    internal static bool TrySplit(string endpoint, int defaultPort, out string host, out int port)
    {
        host = string.Empty;
        port = defaultPort;
        var text = endpoint.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        var colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon)
        {
            if (!int.TryParse(text[(colon + 1)..], out port) || port is < 1 or > 65535)
            {
                return false;
            }

            text = text[..colon];
        }

        host = text;
        return true;
    }
}
