using System.Diagnostics;
using Microsoft.Data.SqlClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>Opens SqlClient connections from connection options (ADR-MDA-011).</summary>
internal sealed class SqlServerConnectionFactory(SqlServerProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const string DefaultDatabase = "master";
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
            new ConnectorId(provider.ErrorPrefix),
            identity,
            version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        return new AdoNetSession(connection, descriptor, provider, options.ReadOnly);
    }

    /// <summary>Builds the SqlClient connection string. The result holds the password: never log it.</summary>
    internal Result<SqlConnectionStringBuilder> BuildConnectionString(ConnectionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return provider.EndpointRequired;
        }

        if (!ServerEndpoint.TryParse(options.Endpoint, out var endpoint))
        {
            return provider.InvalidEndpoint(options.Endpoint.Trim());
        }

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = endpoint.Port is { } port ? $"{endpoint.Host},{port}" : endpoint.Host,
            InitialCatalog = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? DefaultDatabase : options.DatabaseOrCatalog.Trim(),
            Pooling = false,
            ConnectTimeout = (int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600),
            CommandTimeout = AdoNetProvider.DefaultTimeoutSeconds,
            ApplicationName = ApplicationName,
            MultipleActiveResultSets = false,

            // Always encrypted; "Require TLS" adds certificate and host validation.
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = !options.RequireTls,
            ApplicationIntent = options.ReadOnly ? ApplicationIntent.ReadOnly : ApplicationIntent.ReadWrite,
        };

        if (options.UsesAccessToken)
        {
            // The Entra token goes in SqlConnection.AccessToken, which refuses a user, a password or integrated security.
            builder.IntegratedSecurity = false;
        }
        else if (options.Secret is { IsDisposed: false } secret)
        {
            builder.IntegratedSecurity = false;
            builder.UserID = options.UserName?.Trim() ?? string.Empty;
            builder.Password = new string(secret.Value.Span);
        }
        else
        {
            builder.IntegratedSecurity = true;
        }

        return builder;
    }

    private async Task<Result<(SqlConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

        var connection = new SqlConnection(builder.Value.ConnectionString);
        if (options.UsesAccessToken)
        {
            if (options.Secret is not { IsDisposed: false } token)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                return Error.Validation($"{provider.ErrorPrefix}.token_required", "The connection needs an access token from the cloud identity.");
            }

            connection.AccessToken = new string(token.Value.Span);
        }

        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT DB_NAME(), CAST(SERVERPROPERTY('ServerName') AS nvarchar(256)), CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64))";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var server = reader.IsDBNull(1) ? builder.Value.DataSource : reader.GetString(1);
            return (connection, $"{reader.GetString(0)}@{server}", reader.IsDBNull(2) ? null : reader.GetString(2));
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                SqlException sql => provider.MapException(sql),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the SQL Server connection.", ex),
            };
        }
    }
}
