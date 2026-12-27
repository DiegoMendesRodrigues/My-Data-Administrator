namespace MyDataAdministrator.Application.Contracts.GitHosting;

/// <summary>A connected account of GitHub; the token is never part of it.</summary>
public sealed record GitHostAccountDto(Guid Id, string Login, DateTimeOffset CreatedAtUtc);

/// <summary>A repository of GitHub.</summary>
/// <param name="FullName">Owner and name, as <c>owner/name</c>.</param>
/// <param name="Name">Name.</param>
/// <param name="Description">Description, possibly empty.</param>
/// <param name="IsPrivate">Whether it is private.</param>
/// <param name="IsArchived">Whether it is archived.</param>
/// <param name="DefaultBranch">Default branch.</param>
/// <param name="CloneUrl">https address on github.com.</param>
/// <param name="CanAdminister">Whether the account may change its settings.</param>
public sealed record HostedRepositoryDto(
    string FullName, string Name, string Description, bool IsPrivate, bool IsArchived, string DefaultBranch, string CloneUrl, bool CanAdminister);

/// <summary>The repositories of an account.</summary>
/// <param name="Repositories">The repositories.</param>
/// <param name="Truncated">Whether there are more than the application lists.</param>
public sealed record HostedRepositoryListDto(IReadOnlyList<HostedRepositoryDto> Repositories, bool Truncated);

/// <summary>The values to change; a null one is left as it is.</summary>
public sealed record HostedRepositoryPatch(
    string? Name = null, string? Description = null, string? DefaultBranch = null, bool? IsPrivate = null, bool? IsArchived = null);

/// <summary>What can be done to a repository.</summary>
public enum HostedRepositoryAction
{
    /// <summary>Create a repository.</summary>
    Create,

    /// <summary>Change the name.</summary>
    Rename,

    /// <summary>Change the description.</summary>
    SetDescription,

    /// <summary>Change the default branch.</summary>
    SetDefaultBranch,

    /// <summary>Make it private.</summary>
    MakePrivate,

    /// <summary>Make it public.</summary>
    MakePublic,

    /// <summary>Archive it.</summary>
    Archive,

    /// <summary>Take it out of the archive.</summary>
    Unarchive,

    /// <summary>Delete it.</summary>
    Delete,
}

/// <summary>One change asked by the user.</summary>
/// <param name="AccountId">The account.</param>
/// <param name="Action">What to do.</param>
/// <param name="Repository">Full name of the repository, or the name of the new one.</param>
/// <param name="Value">New name, description or branch.</param>
/// <param name="Organization">Organization of a new repository; null for the account.</param>
/// <param name="IsPrivate">Whether a new repository is private.</param>
public sealed record HostedRepositoryChange(
    Guid AccountId, HostedRepositoryAction Action, string Repository, string Value = "", string? Organization = null, bool IsPrivate = true);

/// <summary>The confirmation of one change.</summary>
public sealed record HostedChangePreview(HostedRepositoryChange Change, string Token);
