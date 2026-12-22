using System.Data.Common;
using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Opens DuckDB databases (ADR-MDA-013): an existing file, never created, or <c>:memory:</c> for
/// analysis of CSV, Parquet and JSON files.
/// </summary>
internal sealed class DuckDbConnectionFactory(DuckDbProvider provider, TimeProvider timeProvider)
    : AdoNetConnectionFactory(DuckDbConnector.Id, timeProvider)
{
    public const string InMemory = ":memory:";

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
        new DuckDbSession((DuckDBConnection)connection, descriptor, provider, options.ReadOnly);
}
