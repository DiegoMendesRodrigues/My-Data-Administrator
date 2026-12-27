using MyDataAdministrator.Application.Abstractions.GitHosting;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.GitHosting;

/// <summary>Connects accounts of GitHub (ADR-MDA-105).</summary>
internal sealed class GitHostAccountUseCases(
    IGitHostingClient client, IGitHostAccountRepository accounts, ISecretStore secrets, TimeProvider timeProvider) : IGitHostAccountUseCases
{
    public async Task<Result<IReadOnlyList<GitHostAccountDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var listed = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
        return listed.IsFailure ? listed.Error! : listed.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<GitHostAccountDto>> ConnectAsync(string token, CancellationToken cancellationToken)
    {
        var text = token?.Trim() ?? string.Empty;

        // A token goes into an HTTP header: visible ASCII only.
        if (text.Length is 0 or > 255 || text.Any(c => c is <= ' ' or > '~'))
        {
            return Error.Validation("githost.token_invalid", "The token is not valid.");
        }

        var login = await client.GetLoginAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (login.IsFailure)
        {
            return login.Error!;
        }

        var listed = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        var existing = listed.Value.FirstOrDefault(a => string.Equals(a.Login, login.Value, StringComparison.OrdinalIgnoreCase));
        var stored = await secrets.StoreAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.Error!;
        }

        var account = new StoredGitHostAccount(existing?.Id ?? Guid.NewGuid(), login.Value, stored.Value, existing?.CreatedAtUtc ?? timeProvider.GetUtcNow());
        var saved = await accounts.SaveAsync(account, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            await secrets.DeleteAsync(stored.Value, CancellationToken.None).ConfigureAwait(false);
            return saved.Error!;
        }

        if (existing is not null)
        {
            await secrets.DeleteAsync(existing.Secret, CancellationToken.None).ConfigureAwait(false);
        }

        return ToDto(account);
    }

    public async Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var listed = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        if (listed.Value.FirstOrDefault(a => a.Id == id) is not { } account)
        {
            return Result.Success();
        }

        // The token first: an account that stays can be removed again; a token left behind could not.
        var erased = await secrets.DeleteAsync(account.Secret, cancellationToken).ConfigureAwait(false);
        return erased.IsFailure ? erased : await accounts.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    }

    private static GitHostAccountDto ToDto(StoredGitHostAccount a) => new(a.Id, a.Login, a.CreatedAtUtc);
}
