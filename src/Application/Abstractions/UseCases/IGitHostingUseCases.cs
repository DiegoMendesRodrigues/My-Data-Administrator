using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Accounts of GitHub (RF-MDA-066). The token goes to the secret store, never to the database.</summary>
public interface IGitHostAccountUseCases
{
    /// <summary>The connected accounts.</summary>
    Task<Result<IReadOnlyList<GitHostAccountDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Checks a token on GitHub and stores it.</summary>
    Task<Result<GitHostAccountDto>> ConnectAsync(string token, CancellationToken cancellationToken);

    /// <summary>Forgets an account and deletes its token from the secret store.</summary>
    Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Repositories of an account (RF-MDA-067 to 069). Every change is confirmed and audited.</summary>
public interface IHostedRepositoryUseCases
{
    /// <summary>The repositories of an account.</summary>
    Task<Result<HostedRepositoryListDto>> ListAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Checks a change and issues its confirmation; nothing is changed.</summary>
    Task<Result<HostedChangePreview>> PrepareAsync(HostedRepositoryChange change, CancellationToken cancellationToken);

    /// <summary>Applies a confirmed change, once. Deleting also needs the full name typed by the user.</summary>
    Task<Result<Unit>> ApplyAsync(HostedChangePreview preview, string typedName, CancellationToken cancellationToken);
}
