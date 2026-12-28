using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Opens Db2 connections through the helper process (ADR-MDA-039, ADR-MDA-040). The address is <c>host[:port]</c>, the database
/// field is the database name, and the option <c>client_path</c> names the folder of the IBM client the user installed.
/// </summary>
internal sealed class Db2ConnectionFactory(Db2Provider provider, TimeProvider timeProvider, string providerId, string identityQuery, HostLaunchOptions? launchOverride = null)
    : AdoNetConnectionFactory(provider.ErrorPrefix, timeProvider)
{
    public const int DefaultPort = 50000;

    protected override int? TunnelDefaultPort => DefaultPort;

    /// <summary>Option holding the folder of the IBM client library.</summary>
    public const string ClientPathOption = "client_path";

    /// <summary>Builds the connection string. The result holds the password: never log it.</summary>
    internal Result<string> BuildConnectionString(ConnectionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return provider.EndpointRequired;
        }

        if (!ServerEndpoint.TryParse(options.Endpoint, out var endpoint))
        {
            return provider.InvalidEndpoint(options.Endpoint.Trim());
        }

        var database = options.DatabaseOrCatalog?.Trim();
        if (string.IsNullOrEmpty(database))
        {
            return Error.Validation($"{provider.ErrorPrefix}.database_required", "Enter the name of the database.");
        }

        if (!database.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '$' or '#' or '@'))
        {
            return Error.Validation($"{provider.ErrorPrefix}.database_invalid", "The database name has characters that are not valid.");
        }

        if (options.TransportEndpoint is not null && options.RequireTls)
        {
            return ConnectionOptions.VerifyFullUnsupportedThroughTunnel;
        }

        var parts = new List<string>
        {
            "Server=" + Value(options.TransportEndpoint?.ToString() ?? $"{endpoint.Host}:{endpoint.Port ?? DefaultPort}"),
            "Database=" + Value(database),
            "Pooling=false",
            "Connect Timeout=" + ((int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (options.RequireTls)
        {
            parts.Add("Security=SSL");
            if (TlsMaterial.Check(options.ProviderOptions) is { } tls)
            {
                return tls;
            }

            if (options.ProviderOptions.TryGetValue(TlsOptionKeys.Ca, out var ca))
            {
                parts.Add("SSLServerCertificate=" + Value(ca));
            }
        }

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            parts.Add("UID=" + Value(options.UserName.Trim()));
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            parts.Add("PWD=" + Value(new string(secret.Value.Span)));
        }

        return string.Join(';', parts);
    }

    /// <summary>The helper launch options, from the profile option that names the client folder.</summary>
    internal Result<HostLaunchOptions> BuildLaunch(ConnectionOptions options)
    {
        if (launchOverride is not null)
        {
            return launchOverride;
        }

        string? clientPath = null;
        if (options.ProviderOptions.TryGetValue(ClientPathOption, out var configured) && !string.IsNullOrWhiteSpace(configured))
        {
            clientPath = configured.Trim();
            if (!Path.IsPathFullyQualified(clientPath) || clientPath.Any(char.IsControl) || !Directory.Exists(clientPath))
            {
                return Error.Validation($"{provider.ErrorPrefix}.client_path_invalid", "The 'client_path' option must be the full path of an existing folder.");
            }
        }

        return new HostLaunchOptions(HostLaunchOptions.DefaultHostPath(AppContext.BaseDirectory), clientPath);
    }

    private static string Value(string text) =>
        text.AsSpan().IndexOfAny(";\"'=") >= 0 || text != text.Trim()
            ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : text;

    protected override async Task<Result<OpenedConnection>> OpenConnectionAsync(
        ConnectionOptions options,
        CancellationToken cancellationToken)
    {
        var connectionString = BuildConnectionString(options);
        if (connectionString.IsFailure)
        {
            return connectionString.Error;
        }

        var launch = BuildLaunch(options);
        if (launch.IsFailure)
        {
            return launch.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var connection = new RemoteDbConnection(launch.Value, providerId) { ConnectionString = connectionString.Value };
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = identityQuery;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var identity = $"{reader.GetString(0).Trim()}@{reader.GetString(1).Trim()}";
            return new OpenedConnection(connection, identity, connection.ServerVersion);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return MapOpenFailure(provider, ex, cancellationToken);
        }
    }

    // The driver runs in a helper process and was never run against a real server: no reconnect there (ADR-MDA-056).
    protected override bool SupportsReconnect => false;

    protected override IDatabaseSession CreateSession(DbConnection connection, SessionDescriptor descriptor, ConnectionOptions options) =>
        new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
}
