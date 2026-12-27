using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.GitHosting;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.Application.GitHosting;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Engines.Security;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class GitHostingUseCasesTests
{
    private const string Secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";

    private readonly FakeGitHosting _client = new();
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IConfirmationTokens _tokens =
        new ServiceCollection().AddSingleton(TimeProvider.System).AddMdaSecurity().BuildServiceProvider().GetRequiredService<IConfirmationTokens>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitHostAccountUseCases Accounts => new(_client, _accounts, _secrets, TimeProvider.System);

    private HostedRepositoryUseCases Repositories => new(
        _client, _accounts, _secrets, _tokens,
        new AuditRecorder(_audit, new AuditSettingsStore(new InMemoryPreferenceRepository()), new AuditInsertCounter(), TimeProvider.System,
            NullLogger<AuditRecorder>.Instance));

    private async Task<Guid> ConnectedAsync() => (await Accounts.ConnectAsync(Secret, Ct)).Value.Id;

    [Fact]
    public async Task Connect_KeepsTheTokenOnlyInTheSecretStore_AndReplacesItForTheSameLogin()
    {
        var first = await ConnectedAsync();
        var again = await Accounts.ConnectAsync("  ghp_newtoken00000000000000000000000000  ", Ct);

        Assert.Equal(first, again.Value.Id);
        Assert.Equal("ghp_newtoken00000000000000000000000000", Assert.Single(_secrets.Secrets).Value);
        Assert.DoesNotContain("ghp_", Assert.Single(_accounts.Items).ToString(), StringComparison.Ordinal);

        Assert.True((await Accounts.RemoveAsync(first, Ct)).IsSuccess);
        Assert.Empty(_secrets.Secrets);
        Assert.Empty(_accounts.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("with space")]
    [InlineData("line\nbreak")]
    public async Task Connect_RefusesATextThatCannotBeAToken(string token)
    {
        var result = await Accounts.ConnectAsync(token, Ct);

        Assert.Equal("githost.token_invalid", result.Error!.Code);
        Assert.Empty(_client.Calls);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task Apply_SendsOnce_OnlyWhatWasConfirmed_AndAuditsWithoutNames()
    {
        var account = await ConnectedAsync();
        var preview = (await Repositories.PrepareAsync(new(account, HostedRepositoryAction.MakePublic, "me/secret-project"), Ct)).Value;

        var changed = preview with { Change = preview.Change with { Repository = "me/other" } };
        Assert.Equal("githost.confirmation_expired", (await Repositories.ApplyAsync(changed, string.Empty, Ct)).Error!.Code);

        preview = (await Repositories.PrepareAsync(preview.Change, Ct)).Value;
        Assert.True((await Repositories.ApplyAsync(preview, string.Empty, Ct)).IsSuccess);
        Assert.Equal("githost.confirmation_expired", (await Repositories.ApplyAsync(preview, string.Empty, Ct)).Error!.Code);

        Assert.Equal("update me/secret-project private=False", Assert.Single(_client.Calls, c => c.StartsWith("update", StringComparison.Ordinal)));
        var recorded = Assert.Single(_audit.Items);
        Assert.Equal("githost.makepublic", recorded.Operation);
        Assert.Null(recorded.Target);
        Assert.DoesNotContain("secret-project", recorded.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prepare_AcceptsAManagedAccount()
    {
        var account = await ConnectedAsync();

        Assert.True((await Repositories.PrepareAsync(new(account, HostedRepositoryAction.Archive, "person_company/app"), Ct)).IsSuccess);
    }

    [Fact]
    public async Task Delete_NeedsTheFullNameTyped()
    {
        var account = await ConnectedAsync();
        var preview = (await Repositories.PrepareAsync(new(account, HostedRepositoryAction.Delete, "me/app"), Ct)).Value;

        Assert.Equal("githost.name_mismatch", (await Repositories.ApplyAsync(preview, "app", Ct)).Error!.Code);
        Assert.DoesNotContain(_client.Calls, c => c.StartsWith("delete", StringComparison.Ordinal));

        Assert.True((await Repositories.ApplyAsync(preview, "me/app", Ct)).IsSuccess);
        Assert.Contains("delete me/app", _client.Calls);
    }

    [Theory]
    [InlineData(HostedRepositoryAction.Delete, "me/app/../x", "")]
    [InlineData(HostedRepositoryAction.Delete, "me/..", "")]
    [InlineData(HostedRepositoryAction.Rename, "me/app", "a/b")]
    [InlineData(HostedRepositoryAction.Create, "a b", "")]
    [InlineData(HostedRepositoryAction.Create, "app\n", "")]
    [InlineData(HostedRepositoryAction.Delete, "me\n/app", "")]
    public async Task Prepare_RefusesNamesThatAreNotOfARepository(HostedRepositoryAction action, string repository, string value)
    {
        var account = await ConnectedAsync();

        var result = await Repositories.PrepareAsync(new(account, action, repository, value), Ct);

        Assert.Equal("githost.name_invalid", result.Error!.Code);
    }

    private sealed class InMemoryAccounts : IGitHostAccountRepository
    {
        public List<StoredGitHostAccount> Items { get; } = [];

        public Task<Result<IReadOnlyList<StoredGitHostAccount>>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<StoredGitHostAccount>>.Success(Items.ToArray()));

        public Task<Result<Unit>> SaveAsync(StoredGitHostAccount account, CancellationToken cancellationToken)
        {
            Items.RemoveAll(a => a.Id == account.Id);
            Items.Add(account);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            Items.RemoveAll(a => a.Id == id);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FakeGitHosting : IGitHostingClient
    {
        private static readonly HostedRepositoryDto Repository = new("me/app", "app", "", true, false, "main", "https://github.com/me/app.git", true);

        public List<string> Calls { get; } = [];

        public Task<Result<string>> GetLoginAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken) => Done("login", "me");

        public Task<Result<HostedRepositoryListDto>> ListAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken) =>
            Done("list", new HostedRepositoryListDto([Repository], false));

        public Task<Result<HostedRepositoryDto>> GetAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken) =>
            Done("get " + fullName, Repository);

        public Task<Result<HostedRepositoryDto>> CreateAsync(
            ReadOnlyMemory<char> token, string? organization, string name, string description, bool isPrivate, CancellationToken cancellationToken) =>
            Done($"create {name} private={isPrivate}", Repository);

        public Task<Result<HostedRepositoryDto>> UpdateAsync(
            ReadOnlyMemory<char> token, string fullName, HostedRepositoryPatch patch, CancellationToken cancellationToken) =>
            Done($"update {fullName} private={patch.IsPrivate}", Repository);

        public Task<Result<Unit>> DeleteAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken) =>
            Done("delete " + fullName, Unit.Value);

        private Task<Result<T>> Done<T>(string call, T value)
        {
            Calls.Add(call);
            return Task.FromResult(Result<T>.Success(value));
        }
    }
}
