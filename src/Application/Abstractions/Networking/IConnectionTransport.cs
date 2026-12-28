using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Abstractions.Networking;

/// <summary>Passwords typed in a connection form that is not saved yet. They replace the stored ones.</summary>
/// <param name="Route">SSH password, key passphrase or SOCKS password.</param>
/// <param name="Proxy">Proxy password.</param>
public sealed record TransportSecrets(SecretLease? Route, SecretLease? Proxy);

/// <summary>Use of a route while a connection needs it. Disposing releases it; the last use closes the tunnel.</summary>
public abstract class TransportLease : IAsyncDisposable
{
    /// <summary>Adds the local end of the route to the options; a direct connection returns them unchanged.</summary>
    public abstract ConnectionOptions Apply(ConnectionOptions options);

    /// <summary>Opens the tunnel again when it was lost.</summary>
    public abstract Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken);

    /// <summary>Local end of a forwarding tunnel, for an external program; null for a direct connection.</summary>
    public virtual IPEndPoint? LocalEndpoint => null;

    /// <summary>Raised when the tunnel is lost.</summary>
    public virtual event EventHandler? Dropped
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Turns the route of a profile into something a connection can use.</summary>
public interface IConnectionTransport
{
    /// <summary>Opens, or joins, the route of the profile.</summary>
    Task<Result<TransportLease>> AcquireAsync(ConnectionProfile profile, TransportSecrets? typed, CancellationToken cancellationToken);
}
