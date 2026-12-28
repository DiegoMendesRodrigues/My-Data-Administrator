using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>
/// Opens ODBC connections through the helper process, so that a driver that crashes or hangs never takes the application down
/// (ADR-MDA-004, ADR-MDA-090). The password is put in the connection string only here and only goes through the local channel.
/// </summary>
internal sealed class OdbcConnectionFactory(OdbcProvider provider, TimeProvider timeProvider, HostLaunchOptions? launchOverride = null)
    : AdoNetConnectionFactory(OdbcConnector.Id, timeProvider)
{
    // The driver may not survive a silent reconnection and there is no statement known to be a valid ping.
    protected override bool SupportsReconnect => false;

    protected override async Task<Result<OpenedConnection>> OpenConnectionAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        var connectionString = OdbcConnectionString.Build(options);
        if (connectionString.IsFailure)
        {
            return connectionString.Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var launch = launchOverride ?? new HostLaunchOptions(HostLaunchOptions.DefaultHostPath(AppContext.BaseDirectory));
        var connection = new RemoteDbConnection(launch, OdbcConnector.Id) { ConnectionString = connectionString.Value };
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(options.ConnectTimeout);
            try
            {
                await connection.OpenAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                return new Error($"{provider.ErrorPrefix}.timeout", "The connection timed out.", ErrorCategory.Timeout, IsTransient: true);
            }

            var identity = string.IsNullOrWhiteSpace(options.DatabaseOrCatalog) ? options.Endpoint!.Trim() : $"{options.DatabaseOrCatalog.Trim()} ({options.Endpoint!.Trim()})";
            return new OpenedConnection(connection, identity, connection.ServerVersion);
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
