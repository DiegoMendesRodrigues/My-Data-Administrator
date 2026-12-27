using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.GitHosting;

/// <summary>
/// The REST API of GitHub.com (ADR-MDA-105). The address is fixed, nothing follows a redirect, a change is never
/// repeated and no error carries the token or what the server wrote.
/// </summary>
public interface IGitHostingClient
{
    /// <summary>The login the token belongs to.</summary>
    Task<Result<string>> GetLoginAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken);

    /// <summary>The repositories the account reaches.</summary>
    Task<Result<HostedRepositoryListDto>> ListAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken);

    /// <summary>One repository.</summary>
    Task<Result<HostedRepositoryDto>> GetAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken);

    /// <summary>Creates an empty repository for the account, or for an organization.</summary>
    Task<Result<HostedRepositoryDto>> CreateAsync(
        ReadOnlyMemory<char> token, string? organization, string name, string description, bool isPrivate, CancellationToken cancellationToken);

    /// <summary>Changes one repository; only the values given are sent.</summary>
    Task<Result<HostedRepositoryDto>> UpdateAsync(
        ReadOnlyMemory<char> token, string fullName, HostedRepositoryPatch patch, CancellationToken cancellationToken);

    /// <summary>Deletes one repository.</summary>
    Task<Result<Unit>> DeleteAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken);
}
