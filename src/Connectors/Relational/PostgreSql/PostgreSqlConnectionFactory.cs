using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Opens Npgsql connections from connection options (ADR-MDA-010).</summary>
internal sealed class PostgreSqlConnectionFactory(PostgreSqlProvider provider, TimeProvider timeProvider)
    : AdoNetConnectionFactory(provider.ErrorPrefix, timeProvider)
{
    public const int DefaultPort = 5432;
    public const string DefaultDatabase = "postgres";
    public const string ApplicationName = "My Data Administrator";

    protected override int? TunnelDefaultPort => DefaultPort;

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

        if (TlsMaterial.Check(options.ProviderOptions) is { } tls)
        {
            return tls;
        }

        builder.SslMode = options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) switch
        {
            TlsModes.Disable => SslMode.Disable,
            TlsModes.Allow => SslMode.Allow,
            TlsModes.Prefer => SslMode.Prefer,
            TlsModes.Require => SslMode.Require,
            TlsModes.VerifyCa => SslMode.VerifyCA,
            _ => builder.SslMode,
        };
        builder.RootCertificate = options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Ca);
        builder.SslCertificate = options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Certificate);
        builder.SslKey = options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Key);

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            builder.Username = options.UserName.Trim();
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            builder.Password = new string(secret.Value.Span);
        }

        if (options.TransportEndpoint is { } local)
        {
            builder.Host = local.Address.ToString();
            builder.Port = local.Port;
        }

        if (options.ReadOnly)
        {
            builder.Options = "-c default_transaction_read_only=on";
        }

        return builder;
    }

    protected override async Task<Result<OpenedConnection>> OpenConnectionAsync(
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
        var server = builder.Value.Host;
        if (options.TransportEndpoint is not null && ServerEndpoint.TryParse(options.Endpoint, out var real))
        {
            // The driver connects to the tunnel but checks the certificate and sends SNI for the real server.
            server = real.Host;
            connection.SslClientAuthenticationOptionsCallback = tls => tls.TargetHost = real.Host;
        }

        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            if (connection.PostgresParameters.GetValueOrDefault("standard_conforming_strings") == "off")
            {
                // With it off a backslash escapes the quote, and the server would see other statements than the ones checked here.
                await using var conforming = connection.CreateCommand();
                conforming.CommandText = "SET standard_conforming_strings = on";
                await conforming.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT current_database(), current_setting('server_version')";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var identity = $"{reader.GetString(0)}@{server}";
            var version = reader.GetString(1);
            return new OpenedConnection(connection, identity, version);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return MapOpenFailure(provider, ex, cancellationToken);
        }
    }

    protected override IDatabaseSession CreateSession(DbConnection connection, SessionDescriptor descriptor, ConnectionOptions options) =>
        new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
}
