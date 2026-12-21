using System.Diagnostics;
using FirebirdSql.Data.FirebirdClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>
/// Opens FirebirdClient connections over the network (ADR-MDA-033; never the embedded engine). The address is
/// <c>host[:port]</c> (3050) and the database field is the alias or path of the database on the server.
/// </summary>
internal sealed class FirebirdConnectionFactory(FirebirdProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const int DefaultPort = 3050;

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
    internal Result<FbConnectionStringBuilder> BuildConnectionString(ConnectionOptions options)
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
            return Error.Validation($"{provider.ErrorPrefix}.database_required", "Enter the alias or path of the database on the server.");
        }

        if (database.Any(c => char.IsControl(c) || c == ';'))
        {
            return Error.Validation($"{provider.ErrorPrefix}.database_invalid", "The database name has characters that are not valid.");
        }

        var builder = new FbConnectionStringBuilder
        {
            DataSource = endpoint.Host,
            Port = endpoint.Port ?? DefaultPort,
            Database = database,
            ServerType = FbServerType.Default,
            Pooling = false,
            ConnectionTimeout = (int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600),
            Charset = "UTF8",
            Dialect = 3,

            // Firebird encrypts the wire (not TLS): required when the profile asks for an encrypted connection.
            WireCrypt = options.RequireTls ? FbWireCrypt.Required : FbWireCrypt.Enabled,
        };

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            builder.UserID = options.UserName.Trim();
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            builder.Password = new string(secret.Value.Span);
        }

        return builder;
    }

    private async Task<Result<(FbConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
        ConnectionOptions options,
        CancellationToken cancellationToken)
    {
        var builder = BuildConnectionString(options);
        if (builder.IsFailure)
        {
            return builder.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var connection = new FbConnection(builder.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT RDB$GET_CONTEXT('SYSTEM', 'ENGINE_VERSION') FROM RDB$DATABASE";
            var version = Convert.ToString(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
            var name = builder.Value.Database.Replace('\\', '/');
            var identity = $"{name[(name.LastIndexOf('/') + 1)..]}@{builder.Value.DataSource}";
            return (connection, identity, version);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                FbException fb => provider.MapException(fb),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the Firebird connection.", ex),
            };
        }
    }
}
