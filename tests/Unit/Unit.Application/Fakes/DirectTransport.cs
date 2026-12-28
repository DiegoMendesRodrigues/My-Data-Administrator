using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

internal sealed class NoTunnels : ITunnelFactory
{
    public Task<Result<ISshTunnel>> OpenAsync(SshTunnelRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<SshHostKey>> ProbeHostKeyAsync(SshServer server, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class NoKnownHosts : ISshKnownHostRepository
{
    public Task<Result<SshKnownHost?>> GetAsync(string host, int port, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<IReadOnlyList<SshKnownHost>>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<Unit>> AddAsync(SshKnownHost host, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Every connection goes straight to its server.</summary>
internal sealed class DirectTransport : IConnectionTransport
{
    public Task<Result<TransportLease>> AcquireAsync(ConnectionProfile profile, TransportSecrets? typed, CancellationToken cancellationToken) =>
        Task.FromResult<Result<TransportLease>>(new Lease());

    private sealed class Lease : TransportLease
    {
        public override ConnectionOptions Apply(ConnectionOptions options) => options;

        public override Task<Result<Unit>> EnsureOpenAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Result<Unit>>(Result.Success());
    }
}
