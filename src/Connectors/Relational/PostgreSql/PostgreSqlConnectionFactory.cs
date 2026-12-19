using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Opens Npgsql connections from connection options (ADR-MDA-010).</summary>
internal sealed class PostgreSqlConnectionFactory(PostgreSqlProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const int DefaultPort = 5432;
    public const string DefaultDatabase = "postgres";
    public const string ApplicationName = "My Data Administrator";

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
            new ConnectorId(PostgreSqlConnector.Id),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
    }

    /// <summary>Builds the Npgsql connection string. The result holds the password: never log it.</summary>
    internal Result<NpgsqlConnectionStringBuilder> BuildConnectionString(ConnectionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return provider.EndpointRequired;
        }

        if (!ServerEndpoint.TryParse(options.Endpoint, out var endpoint))
        {
            return provider.InvalidEndpoint(options.Endpoint.Trim());
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = endpoint.Host,
            Port = endpoint.Port ?? DefaultPort,
            Database = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? DefaultDatabase : options.DatabaseOrCatalog.Trim(),
            Pooling = false,
            Timeout = (int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 1024),
            CommandTimeout = AdoNetProvider.DefaultTimeoutSeconds,
            SslMode = options.RequireTls ? SslMode.VerifyFull : SslMode.Prefer,
            ApplicationName = ApplicationName,
            IncludeErrorDetail = false,
        };

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            builder.Username = options.UserName.Trim();
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            builder.Password = new string(secret.Value.Span);
        }

        if (options.ReadOnly)
        {
            builder.Options = "-c default_transaction_read_only=on";
        }

        return builder;
    }

    private async Task<Result<(NpgsqlConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

        var connection = new NpgsqlConnection(builder.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT current_database(), current_setting('server_version')";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var identity = $"{reader.GetString(0)}@{builder.Value.Host}";
            var version = reader.GetString(1);
            return (connection, identity, version);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                NpgsqlException npgsql => provider.MapException(npgsql),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the PostgreSQL connection.", ex),
            };
        }
    }
}
