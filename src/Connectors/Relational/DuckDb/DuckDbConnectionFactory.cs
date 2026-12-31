using System.Data.Common;
using System.Net;
using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;
using Npgsql;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Opens DuckDB databases (ADR-MDA-013): an existing file, never created, or <c>:memory:</c> for
/// analysis of CSV, Parquet and JSON files. A profile with a user name is a DuckDB server that speaks the PostgreSQL
/// wire protocol (ADR-MDA-065).
/// </summary>
internal sealed class DuckDbConnectionFactory(DuckDbProvider provider, TimeProvider timeProvider)
    : AdoNetConnectionFactory(DuckDbConnector.Id, timeProvider)
{
    public const string InMemory = ":memory:";
    public const int DefaultServerPort = 5432;

    /// <summary>The connection string of a server. It holds the password: never log it.</summary>
    internal Result<NpgsqlConnectionStringBuilder> BuildServerConnectionString(ConnectionOptions options)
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
            Port = endpoint.Port ?? DefaultServerPort,
            Username = options.UserName?.Trim(),
            Pooling = false,
            Timeout = (int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 1024),
            CommandTimeout = AdoNetProvider.DefaultTimeoutSeconds,
            // Outside this computer the password and the data never travel in clear, even when the certificate is not checked.
            SslMode = options.RequireTls ? SslMode.VerifyFull : IsThisComputer(endpoint.Host) ? SslMode.Prefer : SslMode.Require,
            ApplicationName = "My Data Administrator",
            IncludeErrorDetail = false,
        };

        // The server is not PostgreSQL: the driver must not read PostgreSQL's type catalog. The replacement of this
        // setting asks for a data source per connection, which buys nothing without pooling.
#pragma warning disable CS0618
        builder.ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading;
#pragma warning restore CS0618
        if (!string.IsNullOrWhiteSpace(options.DatabaseOrCatalog))
        {
            builder.Database = options.DatabaseOrCatalog.Trim();
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            builder.Password = new string(secret.Value.Span);
        }

        return builder;
    }

    /// <summary>The loopback address, or the folder of a Unix socket.</summary>
    private static bool IsThisComputer(string host) =>
        host.StartsWith('/')
        || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));

    /// <summary>Builds the connection string; checks that a database file exists.</summary>
    internal Result<string> BuildConnectionString(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return provider.EndpointRequired;
        }

        var memory = string.Equals(endpoint, InMemory, StringComparison.OrdinalIgnoreCase);
        if (memory && options.ReadOnly)
        {
            return provider.ReadOnlyMemory;
        }

        string dataSource;
        if (memory)
        {
            dataSource = InMemory;
        }
        else
        {
            if (endpoint.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || endpoint.Contains('\0', StringComparison.Ordinal))
            {
                return provider.InvalidEndpoint(endpoint);
            }

            dataSource = Path.GetFullPath(endpoint);
            if (!File.Exists(dataSource))
            {
                return provider.FileNotFound(dataSource);
            }
        }

        // The builder quotes values, so a path with ';' or '=' stays one value.
        var builder = new DbConnectionStringBuilder
        {
            ["Data Source"] = dataSource,

            // The connector never downloads extensions on its own (ADR-MDA-002); core extensions
            // shipped with the engine (parquet, json, icu) still load.
            ["autoinstall_known_extensions"] = "false",
            ["allow_community_extensions"] = "false",
        };
        if (options.ReadOnly)
        {
            builder["ACCESS_MODE"] = "READ_ONLY";
        }

        return builder.ConnectionString;
    }

    protected override async Task<Result<OpenedConnection>> OpenConnectionAsync(
        ConnectionOptions options,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            return await OpenServerAsync(options, cancellationToken).ConfigureAwait(false);
        }

        var connectionString = BuildConnectionString(options);
        if (connectionString.IsFailure)
        {
            return connectionString.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        // Opening an embedded database blocks: keep it off the caller's thread.
        return await Task.Run(() => Open(connectionString.Value, options.Endpoint!.Trim()), CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<Result<OpenedConnection>> OpenServerAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        var builder = BuildServerConnectionString(options);
        if (builder.IsFailure)
        {
            return builder.Error;
        }

        var connection = new DuckDbServerConnection(new NpgsqlConnection(builder.Value.ConnectionString));
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT version()";
            var version = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
            return new OpenedConnection(connection, builder.Value.Host!, version);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return MapOpenFailure(provider, ex, cancellationToken);
        }
    }

    private Result<OpenedConnection> Open(string connectionString, string endpoint)
    {
        var connection = new DuckDBConnection(connectionString);
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT version()";
            var version = command.ExecuteScalar() as string;
            var identity = string.Equals(endpoint, InMemory, StringComparison.OrdinalIgnoreCase) ? "memory" : Path.GetFileName(endpoint);
            return new OpenedConnection(connection, identity, version);
        }
        catch (Exception ex)
        {
            connection.Dispose();
            return MapOpenFailure(provider, ex, CancellationToken.None);
        }
    }

    protected override IDatabaseSession CreateSession(DbConnection connection, SessionDescriptor descriptor, ConnectionOptions options) =>
        new DuckDbSession(connection, descriptor, provider, options.ReadOnly);
}
