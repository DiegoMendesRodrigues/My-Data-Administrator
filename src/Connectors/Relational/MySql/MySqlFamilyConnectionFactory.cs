using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;
using MySqlConnector;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>Opens MySqlConnector connections from connection options (ADR-MDA-012).</summary>
internal sealed class MySqlFamilyConnectionFactory(MySqlFamilyProvider provider, TimeProvider timeProvider)
    : AdoNetConnectionFactory(provider.ConnectorId, timeProvider)
{
    public const uint DefaultPort = 3306;
    public const string ApplicationName = "My Data Administrator";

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

            // By default the driver sends the isolation level and START TRANSACTION together. Some hosted servers (proxies)
            // number the second answer wrongly or hang up, and every transaction would break the connection.
            Pipelining = false,
        };

        if (TlsMaterial.Load(options.ProviderOptions) is { IsFailure: true } tls)
        {
            return tls.Error!;
        }

        builder.SslMode = options.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) switch
        {
            TlsModes.Disable => MySqlSslMode.None,
            TlsModes.Prefer => MySqlSslMode.Preferred,
            TlsModes.Require => MySqlSslMode.Required,
            TlsModes.VerifyCa => MySqlSslMode.VerifyCA,
            _ => builder.SslMode,
        };
        if (options.ProviderOptions.TryGetValue(TlsOptionKeys.Ca, out var ca))
        {
            builder.SslCa = ca;
        }

        if (options.ProviderOptions.TryGetValue(TlsOptionKeys.Certificate, out var certificate) && options.ProviderOptions.TryGetValue(TlsOptionKeys.Key, out var key))
        {
            builder.SslCert = certificate;
            builder.SslKey = key;
        }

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
            return new OpenedConnection(connection, identity, reader.GetString(1));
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
