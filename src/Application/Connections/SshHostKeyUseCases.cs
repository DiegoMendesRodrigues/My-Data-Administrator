using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Reads, trusts and forgets SSH server keys (ADR-MDA-088). A changed key can only be forgotten and confirmed again.</summary>
internal sealed class SshHostKeyUseCases(
    ITunnelFactory tunnels,
    ISshKnownHostRepository known,
    IConnectionProfileRepository profiles,
    ISecretStore secrets,
    TimeProvider timeProvider) : ISshHostKeyUseCases
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(30);

    public async Task<Result<SshHostKeyDto>> ProbeAsync(
        NetworkRouteDto route, string? proxyPassword, Guid? connectionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        var parsed = RouteRules.Parse(route);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var target = parsed.Value;
        SecretLease? proxySecret = null;
        try
        {
            SshProxyRequest? proxy = null;
            if (target.Proxy is { } hop)
            {
                if (!string.IsNullOrEmpty(proxyPassword))
                {
                    proxySecret = new SecretLease(proxyPassword.ToCharArray());
                }
                else if (connectionId is { } id && id != Guid.Empty)
                {
                    var saved = await profiles.GetAsync(new ConnectionId(id), cancellationToken);
                    // The stored proxy password only goes to the proxy it was saved for.
                    if (saved.IsSuccess && saved.Value.Route?.Proxy is { Secret: { } reference } stored
                        && stored with { Secret = null } == hop)
                    {
                        var acquired = await secrets.AcquireAsync(reference, cancellationToken);
                        if (acquired.IsFailure)
                        {
                            return acquired.Error;
                        }

                        proxySecret = acquired.Value;
                    }
                }

                proxy = new SshProxyRequest(hop.Kind, hop.Host, hop.Port, hop.UserName, proxySecret);
            }

            var presented = await tunnels.ProbeHostKeyAsync(new SshServer(target.Host, target.Port, proxy, ProbeTimeout), cancellationToken);
            if (presented.IsFailure)
            {
                return presented.IsCancelled ? Result<SshHostKeyDto>.Cancelled() : presented.Error;
            }

            var trusted = await known.GetAsync(target.Host, target.Port, cancellationToken);
            if (trusted.IsFailure)
            {
                return trusted.Error;
            }

            var key = presented.Value;
            var status = trusted.Value is not { } entry
                ? SshHostKeyStatus.Unknown
                : entry.Algorithm == key.Algorithm && entry.Sha256 == key.Sha256 ? SshHostKeyStatus.Known : SshHostKeyStatus.Changed;
            return new SshHostKeyDto(target.Host, target.Port, status, key.Algorithm, key.Sha256);
        }
        finally
        {
            proxySecret?.Dispose();
        }
    }

    public async Task<Result<Unit>> TrustAsync(SshHostKeyDto key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Status != SshHostKeyStatus.Unknown
            ? Error.Validation("ssh.host_key_not_unknown", "Only the key of a server without a trusted one can be trusted.")
            : await known.AddAsync(new SshKnownHost(key.Host, key.Port, key.Algorithm, key.Sha256, timeProvider.GetUtcNow()), cancellationToken);
    }

    public async Task<Result<IReadOnlyList<SshKnownHostDto>>> ListAsync(CancellationToken cancellationToken) =>
        (await known.ListAsync(cancellationToken)).Map<IReadOnlyList<SshKnownHostDto>>(
            hosts => [.. hosts.Select(h => new SshKnownHostDto(h.Host, h.Port, h.Algorithm, h.Sha256, h.AddedAtUtc))]);

    public Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken) =>
        known.RemoveAsync(host, port, cancellationToken);
}
