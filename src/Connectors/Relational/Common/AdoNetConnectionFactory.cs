using System.Data.Common;
using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>A connection that was just opened, with what the server said about itself.</summary>
/// <param name="Connection">The open connection; whoever receives it owns it.</param>
/// <param name="Identity">Database and server shown to the user, without credentials.</param>
/// <param name="Version">Server version, when known.</param>
public sealed record OpenedConnection(DbConnection Connection, string Identity, string? Version);

/// <summary>
/// Tests and opens connections of an ADO.NET driver: the connector opens the connection, this class measures the test,
/// describes the session and hands the connection over.
/// </summary>
/// <param name="connectorId">Connector ID written in the session descriptor.</param>
/// <param name="timeProvider">Clock.</param>
public abstract class AdoNetConnectionFactory(string connectorId, TimeProvider timeProvider) : IConnectionFactory
{
    /// <inheritdoc />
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

    /// <inheritdoc />
    public async Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var opened = await OpenConnectionAsync(options, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var descriptor = new SessionDescriptor(
            SessionId.New(),
            options.ConnectionId,
            new ConnectorId(connectorId),
            opened.Value.Identity,
            opened.Value.Version,
            timeProvider.GetUtcNow(),
            SessionState.Open);
        var session = CreateSession(opened.Value.Connection, descriptor, options);
        if (session is AdoNetSession adoNet && SupportsReconnect)
        {
            adoNet.Clock = timeProvider;
            adoNet.Reopen = async (again, token) =>
                (await OpenConnectionAsync(again, token).ConfigureAwait(false)).Map(o => o.Connection);
        }

        return Result<IDatabaseSession>.Success(session);
    }

    /// <summary>Port used when the address names none; null when the connector has no tunnel.</summary>
    protected virtual int? TunnelDefaultPort => null;

    /// <inheritdoc />
    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (TunnelDefaultPort is not { } defaultPort)
        {
            return Error.Unsupported("connection.route_unsupported", "This connector does not support a tunnel or proxy.");
        }

        return ServerEndpoint.TryParse(options.Endpoint, out var endpoint) && !endpoint.Host.Contains('\\', StringComparison.Ordinal)
            ? new TunnelTarget.Forward(endpoint.Host, endpoint.Port ?? defaultPort)
            : Error.Validation("connection.route_address", "A tunnel needs an address written as host or host:port.");
    }

    /// <summary>Whether a dropped connection is opened again by the session.</summary>
    protected virtual bool SupportsReconnect => true;

    /// <summary>Opens a connection and reads the identity and version of the server; on failure nothing stays open.</summary>
    protected abstract Task<Result<OpenedConnection>> OpenConnectionAsync(ConnectionOptions options, CancellationToken cancellationToken);

    /// <summary>Creates the session that owns <paramref name="connection"/>.</summary>
    protected abstract IDatabaseSession CreateSession(DbConnection connection, SessionDescriptor descriptor, ConnectionOptions options);

    /// <summary>The error for an exception thrown while opening; anything the provider does not know is a defect and is thrown.</summary>
    protected static Error MapOpenFailure(AdoNetProvider provider, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested => Error.Cancelled,
            DbException db => provider.MapException(db),
            _ when provider.MapOtherException(exception) is { } error => error,
            _ => throw new InvalidOperationException($"Unexpected failure while opening the {provider.DisplayName} connection.", exception),
        };
    }
}
