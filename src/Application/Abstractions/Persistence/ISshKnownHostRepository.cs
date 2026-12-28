using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>A server key the user trusts (ADR-MDA-088). Public data: it is what the server shows to anyone.</summary>
/// <param name="Host">Server host, in lower case.</param>
/// <param name="Port">Server port.</param>
/// <param name="Algorithm">Key algorithm.</param>
/// <param name="Sha256">SHA-256 of the key, in Base64 without padding.</param>
/// <param name="AddedAtUtc">When the user trusted it.</param>
public sealed record SshKnownHost(string Host, int Port, string Algorithm, string Sha256, DateTimeOffset AddedAtUtc);

/// <summary>Local storage of the trusted SSH server keys: at most one per host and port.</summary>
public interface ISshKnownHostRepository
{
    /// <summary>Gets the trusted key of a server, or null when there is none.</summary>
    Task<Result<SshKnownHost?>> GetAsync(string host, int port, CancellationToken cancellationToken);

    /// <summary>Lists every trusted key.</summary>
    Task<Result<IReadOnlyList<SshKnownHost>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds the key of a server that has none; a server with a key keeps it.</summary>
    Task<Result<Unit>> AddAsync(SshKnownHost host, CancellationToken cancellationToken);

    /// <summary>Forgets the key of a server.</summary>
    Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken);
}
