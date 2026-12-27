using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.GitHosting;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.GitHosting;

/// <summary>Lists and changes repositories (ADR-MDA-105): confirmed, sent once and audited without names.</summary>
internal sealed partial class HostedRepositoryUseCases(
    IGitHostingClient client,
    IGitHostAccountRepository accounts,
    ISecretStore secrets,
    IConfirmationTokens tokens,
    AuditRecorder audit) : IHostedRepositoryUseCases
{
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,38}\z")]
    private static partial Regex Owner(); // The underscore is in the names of managed company accounts.

    [GeneratedRegex(@"\A(?!\.{1,2}\z)[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex Name();

    public Task<Result<HostedRepositoryListDto>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
        WithTokenAsync(accountId, token => client.ListAsync(token, cancellationToken), cancellationToken);

    public async Task<Result<HostedChangePreview>> PrepareAsync(HostedRepositoryChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var valid = Validate(change);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        var listed = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        return listed.Value.Any(a => a.Id == change.AccountId)
            ? new HostedChangePreview(change, tokens.Issue(change.AccountId, HashOf(change)).Token)
            : NoAccount;
    }

    public async Task<Result<Unit>> ApplyAsync(HostedChangePreview preview, string typedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var change = preview.Change;
        var valid = Validate(change);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        if (change.Action == HostedRepositoryAction.Delete && !string.Equals(typedName?.Trim(), change.Repository, StringComparison.Ordinal))
        {
            return Error.Validation("githost.name_mismatch", "Type the full name of the repository to delete it.");
        }

        if (!tokens.TryConsume(preview.Token, change.AccountId, HashOf(change)))
        {
            return Error.Conflict("githost.confirmation_expired", "Ask again.");
        }

        var applied = await WithTokenAsync(change.AccountId, token => SendAsync(token, change, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        await audit.RecordRemoteAsync(
            "githost." + change.Action.ToString().ToLowerInvariant(),
            applied.IsSuccess ? AuditOutcome.Succeeded : applied.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed,
            applied.IsSuccess ? null : applied.Error?.Code).ConfigureAwait(false);
        return applied;
    }

    private static Error NoAccount => Error.NotFound("githost.account_not_found", "The account no longer exists.");

    private async Task<Result<Unit>> SendAsync(ReadOnlyMemory<char> token, HostedRepositoryChange change, CancellationToken cancellationToken)
    {
        if (change.Action == HostedRepositoryAction.Delete)
        {
            return await client.DeleteAsync(token, change.Repository, cancellationToken).ConfigureAwait(false);
        }

        var sent = change.Action == HostedRepositoryAction.Create
            ? await client.CreateAsync(token, change.Organization, change.Repository, change.Value, change.IsPrivate, cancellationToken).ConfigureAwait(false)
            : await client.UpdateAsync(token, change.Repository, PatchOf(change), cancellationToken).ConfigureAwait(false);
        return sent.IsSuccess ? Result.Success() : sent.IsCancelled ? Result<Unit>.Cancelled() : sent.Error!;
    }

    private static HostedRepositoryPatch PatchOf(HostedRepositoryChange change) => change.Action switch
    {
        HostedRepositoryAction.Rename => new(Name: change.Value),
        HostedRepositoryAction.SetDescription => new(Description: change.Value),
        HostedRepositoryAction.SetDefaultBranch => new(DefaultBranch: change.Value),
        HostedRepositoryAction.MakePrivate => new(IsPrivate: true),
        HostedRepositoryAction.MakePublic => new(IsPrivate: false),
        HostedRepositoryAction.Archive => new(IsArchived: true),
        HostedRepositoryAction.Unarchive => new(IsArchived: false),
        _ => new(),
    };

    private static Result<Unit> Validate(HostedRepositoryChange change)
    {
        var parts = change.Repository.Split('/');
        var target = change.Action == HostedRepositoryAction.Create
            ? Name().IsMatch(change.Repository) && (change.Organization is null || Owner().IsMatch(change.Organization))
            : parts.Length == 2 && Owner().IsMatch(parts[0]) && Name().IsMatch(parts[1]);
        if (!target || (change.Action == HostedRepositoryAction.Rename && !Name().IsMatch(change.Value)))
        {
            return Error.Validation("githost.name_invalid", "The name of the repository is not valid.");
        }

        if (change.Value.Length > 350 || change.Value.Any(char.IsControl)
            || (change.Action == HostedRepositoryAction.SetDefaultBranch && (change.Value.Length == 0 || change.Value.Any(char.IsWhiteSpace))))
        {
            return Error.Validation("githost.value_invalid", "The value is not valid.");
        }

        return Result.Success();
    }

    private static string HashOf(HostedRepositoryChange change) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(change))));

    private async Task<Result<T>> WithTokenAsync<T>(
        Guid accountId, Func<ReadOnlyMemory<char>, Task<Result<T>>> action, CancellationToken cancellationToken)
    {
        var listed = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        if (listed.Value.FirstOrDefault(a => a.Id == accountId) is not { } account)
        {
            return NoAccount;
        }

        var lease = await secrets.AcquireAsync(account.Secret, cancellationToken).ConfigureAwait(false);
        if (lease.IsFailure)
        {
            return lease.Error!;
        }

        using var held = lease.Value;
        return await action(held.Value.ToString().AsMemory()).ConfigureAwait(false);
    }
}
