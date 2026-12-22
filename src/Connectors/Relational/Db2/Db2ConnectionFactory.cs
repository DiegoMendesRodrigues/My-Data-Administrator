using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Opens Db2 connections through the helper process (ADR-MDA-039, ADR-MDA-040). The address is <c>host[:port]</c>, the database
/// field is the database name, and the option <c>client_path</c> names the folder of the IBM client the user installed.
/// </summary>
internal sealed class Db2ConnectionFactory(Db2Provider provider, TimeProvider timeProvider, string providerId, string identityQuery, HostLaunchOptions? launchOverride = null) : IConnectionFactory
{
    public const int DefaultPort = 50000;

    /// <summary>Option holding the folder of the IBM client library.</summary>
    public const string ClientPathOption = "client_path";

    public async Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var started = Stopwatch.GetTimestamp();
        var opened = await OpenConnectionAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await using var connection = opened.Value.Connection;
        return new ConnectionTestInfo(opened.Value.Identity, opened.Value.Version, Stopwatch.GetElapsedTime(started));
    }

    public async Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var opened = await OpenConnectionAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var (connection, identity, version) = opened.Value;
        var descriptor = new SessionDescriptor(
            SessionId.New(),
            options.ConnectionId,
            new ConnectorId(provider.ErrorPrefix),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
    }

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

        var parts = new List<string>
        {
            "Server=" + Value($"{endpoint.Host}:{endpoint.Port ?? DefaultPort}"),
            "Database=" + Value(database),
            "Pooling=false",
            "Connect Timeout=" + ((int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (options.RequireTls)
        {
            parts.Add("Security=SSL");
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
        text.Contains(';', StringComparison.Ordinal) || text.Contains('"', StringComparison.Ordinal) || text.Contains('=', StringComparison.Ordinal)
            ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : text;

    private async Task<Result<(RemoteDbConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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
            return (connection, identity, connection.ServerVersion);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                RemoteDbException remote => provider.MapException(remote),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the connection through the helper.", ex),
            };
        }
    }
}
