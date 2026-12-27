using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>A stored account of GitHub: who, and where the token is.</summary>
public sealed record StoredGitHostAccount(Guid Id, string Login, SecretReference Secret, DateTimeOffset CreatedAtUtc);

/// <summary>Accounts of GitHub in the local database (ADR-MDA-105).</summary>
public interface IGitHostAccountRepository
{
    /// <summary>All accounts.</summary>
    Task<Result<IReadOnlyList<StoredGitHostAccount>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds an account, or replaces the one with the same id.</summary>
    Task<Result<Unit>> SaveAsync(StoredGitHostAccount account, CancellationToken cancellationToken);

    /// <summary>Removes an account.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
