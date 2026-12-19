using System.Diagnostics;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Opens SQLite files. Files are never created (a mistyped path must fail), read-only profiles
/// open with <c>Mode=ReadOnly</c>, and pooling is off so closing a session releases the file.
/// </summary>
internal sealed class SqliteConnectionFactory(TimeProvider timeProvider) : IConnectionFactory
{
    private const string InMemory = ":memory:";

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
            new ConnectorId(SqliteConnector.Id),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new SqliteSession(connection, descriptor);
    }

    internal static Result<string> BuildConnectionString(ConnectionOptions options)
    {
        var endpoint = options.Endpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint))
        {
            return SqliteErrors.EndpointRequired;
        }

        // A URI file name could carry its own mode= and override the read-only mode below.
        if (endpoint.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteErrors.UriEndpointRejected;
        }

        string dataSource;
        if (endpoint == InMemory)
        {
            dataSource = InMemory;
        }
        else
        {
            dataSource = Path.GetFullPath(endpoint);
            if (!File.Exists(dataSource))
            {
                return SqliteErrors.FileNotFound(dataSource);
            }
        }

        return new SqliteConnectionStringBuilder
        {
            DataSource = dataSource,
            Mode = options.ReadOnly && dataSource != InMemory ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
            DefaultTimeout = 30,
        }.ToString();
    }

    private static async Task<Result<(SqliteConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

        var connection = new SqliteConnection(connectionString.Value);
        try
        {
            // The driver is synchronous; keep it off the caller's thread.
            var version = await Task.Run(
                () =>
                {
                    connection.Open();
                    using var command = connection.CreateCommand();

                    // Reading the schema proves the file is a database (opening alone does not).
                    command.CommandText = "SELECT count(*) FROM sqlite_schema; SELECT sqlite_version();";
                    using var reader = command.ExecuteReader();
                    reader.NextResult();
                    reader.Read();
                    return reader.GetString(0);
                },
                CancellationToken.None).ConfigureAwait(false);

            var identity = connection.DataSource is InMemory or "" ? InMemory : Path.GetFileName(connection.DataSource);
            return (connection, identity, version);
        }
        catch (SqliteException ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return SqliteErrors.From(ex, cancelled: false);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
