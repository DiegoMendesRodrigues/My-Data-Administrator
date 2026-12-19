using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MySqlConnector;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>Opens MySqlConnector connections from connection options (ADR-MDA-012).</summary>
internal sealed class MySqlFamilyConnectionFactory(MySqlFamilyProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const uint DefaultPort = 3306;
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
            new ConnectorId(provider.ConnectorId),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
    }

    /// <summary>Builds the connection string. The result holds the password: never log it.</summary>
    internal Result<MySqlConnectionStringBuilder> BuildConnectionString(ConnectionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return provider.EndpointRequired;
        }

        if (!ServerEndpoint.TryParse(options.Endpoint, out var endpoint) || endpoint.Host.Contains('\\', StringComparison.Ordinal))
        {
            return provider.InvalidEndpoint(options.Endpoint.Trim());
        }

        var builder = new MySqlConnectionStringBuilder
        {
            Server = endpoint.Host,
            Port = endpoint.Port is { } port ? (uint)port : DefaultPort,
            Pooling = false,
            ConnectionTimeout = (uint)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600),
            DefaultCommandTimeout = AdoNetProvider.DefaultTimeoutSeconds,
            SslMode = options.RequireTls ? MySqlSslMode.VerifyFull : MySqlSslMode.Preferred,
            ApplicationName = ApplicationName,

            // Scripts use @variables; named parameters still bind.
            AllowUserVariables = true,

            // Zero dates ('0000-00-00') come back as MySqlDateTime instead of failing the read.
            AllowZeroDateTime = true,
        };

        if (!string.IsNullOrWhiteSpace(options.DatabaseOrCatalog))
        {
            builder.Database = options.DatabaseOrCatalog.Trim();
        }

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

    private async Task<Result<(MySqlConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

        var connection = new MySqlConnection(builder.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();

            // Read-only profiles: the server rejects writes in this session (error 1792).
            command.CommandText = (options.ReadOnly ? "SET SESSION TRANSACTION READ ONLY; " : string.Empty) + "SELECT DATABASE(), VERSION()";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var database = reader.IsDBNull(0) ? null : reader.GetString(0);
            var identity = database is null ? builder.Value.Server : $"{database}@{builder.Value.Server}";
            return (connection, identity, reader.GetString(1));
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                MySqlException mysql => provider.MapException(mysql),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException($"Unexpected failure while opening the {provider.DisplayName} connection.", ex),
            };
        }
    }
}
