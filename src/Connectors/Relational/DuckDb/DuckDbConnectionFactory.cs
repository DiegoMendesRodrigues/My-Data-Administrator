using System.Data.Common;
using System.Diagnostics;
using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Opens DuckDB databases (ADR-MDA-013): an existing file, never created, or <c>:memory:</c> for
/// analysis of CSV, Parquet and JSON files.
/// </summary>
internal sealed class DuckDbConnectionFactory(DuckDbProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const string InMemory = ":memory:";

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
            new ConnectorId(DuckDbConnector.Id),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new DuckDbSession(connection, descriptor, provider, options.ReadOnly);
    }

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

    private async Task<Result<(DuckDBConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

    private Result<(DuckDBConnection Connection, string Identity, string? Version)> Open(string connectionString, string endpoint)
    {
        var connection = new DuckDBConnection(connectionString);
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT version()";
            var version = command.ExecuteScalar() as string;
            var identity = string.Equals(endpoint, InMemory, StringComparison.OrdinalIgnoreCase) ? "memory" : Path.GetFileName(endpoint);
            return (connection, identity, version);
        }
        catch (Exception ex)
        {
            connection.Dispose();
            return ex switch
            {
                DbException db => provider.MapException(db),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the DuckDB database.", ex),
            };
        }
    }
}
