using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using Oracle.ManagedDataAccess.Client;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>
/// Opens ODP.NET connections from connection options (ADR-MDA-032). The address is <c>host[:port]</c>, the database
/// field is the service name, and the data source is built as an Easy Connect string (<c>tcps://</c> when TLS is required).
/// </summary>
internal sealed class OracleConnectionFactory(OracleProvider provider, TimeProvider timeProvider) : IConnectionFactory
{
    public const int DefaultPort = 1521;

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
    internal Result<OracleConnectionStringBuilder> BuildConnectionString(ConnectionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return provider.EndpointRequired;
        }

        if (!ServerEndpoint.TryParse(options.Endpoint, out var endpoint))
        {
            return provider.InvalidEndpoint(options.Endpoint.Trim());
        }

        var service = options.DatabaseOrCatalog?.Trim();
        if (string.IsNullOrEmpty(service))
        {
            return Error.Validation($"{provider.ErrorPrefix}.service_required", "Enter the service name of the database (for example FREEPDB1).");
        }

        if (!service.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or '$' or '#'))
        {
            return Error.Validation($"{provider.ErrorPrefix}.service_invalid", "The service name has characters that are not valid.");
        }

        var host = endpoint.Host.Contains(':', StringComparison.Ordinal) ? $"[{endpoint.Host}]" : endpoint.Host;
        var dataSource = $"{(options.RequireTls ? "tcps://" : string.Empty)}{host}:{endpoint.Port ?? DefaultPort}/{service}";
        var builder = new OracleConnectionStringBuilder
        {
            DataSource = dataSource,
            Pooling = false,
            ConnectionTimeout = (int)Math.Clamp(options.ConnectTimeout.TotalSeconds, 1, 600),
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

    private async Task<Result<(OracleConnection Connection, string Identity, string? Version)>> OpenConnectionAsync(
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

        var connection = new OracleConnection(builder.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT SYS_CONTEXT('USERENV', 'SESSION_USER'), SYS_CONTEXT('USERENV', 'SERVICE_NAME') FROM DUAL";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var identity = $"{reader.GetString(0)}@{reader.GetString(1)}";
            return (connection, identity, connection.ServerVersion);
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return ex switch
            {
                OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
                OracleException oracle => provider.MapException(oracle),
                _ when provider.MapOtherException(ex) is { } error => error,
                _ => throw new InvalidOperationException("Unexpected failure while opening the Oracle connection.", ex),
            };
        }
    }
}
