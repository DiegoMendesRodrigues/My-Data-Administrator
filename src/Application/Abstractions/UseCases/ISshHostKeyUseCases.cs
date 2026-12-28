using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The SSH server keys the user trusts (ADR-MDA-088).</summary>
public interface ISshHostKeyUseCases
{
    /// <summary>Reads the key the server of the route presents, without authenticating, and compares it with the trusted one.</summary>
    Task<Result<SshHostKeyDto>> ProbeAsync(NetworkRouteDto route, string? proxyPassword, Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Trusts a key the user confirmed. A server that already has another key keeps it.</summary>
    Task<Result<Unit>> TrustAsync(SshHostKeyDto key, CancellationToken cancellationToken);

    /// <summary>Lists the trusted keys.</summary>
    Task<Result<IReadOnlyList<SshKnownHostDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the key of a server.</summary>
    Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken);
}
