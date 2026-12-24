using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class AiProviderUseCasesTests
{
    private readonly MemoryAiProviders _providers = new();
    private readonly MemoryAiConsents _consents = new();
    private readonly FakeAiProvider _adapter = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly InMemoryPreferenceRepository _preferences = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private AiProviderUseCases Create() =>
        new(_providers, new FakeAiRegistry(_adapter), _consents, new AiSettingsStore(_preferences), _secrets, new FakeTimeProvider(), new NoLocalAi());

    private sealed class NoLocalAi : MyDataAdministrator.Application.Abstractions.Ai.ILocalAiDetector
    {
        public Task<bool> IsAvailableAsync(string kind, Uri endpoint, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private static SaveAiProviderRequest Request(string endpoint = "", string? key = null, Guid? id = null) =>
        new(id, AiProviderKinds.Ollama, "Local", endpoint, "llama", key);

    [Fact]
    public async Task AiIsOffByDefaultAndNothingIsCalled()
    {
        var useCases = Create();
        var saved = await useCases.SaveAsync(Request(), Token);

        var listed = await useCases.ListModelsAsync(saved.Value.Id, Token);

        Assert.False((await useCases.GetSettingsAsync(Token)).Value.Enabled);
        Assert.Equal("ai.disabled", listed.Error!.Code);
        Assert.Equal(0, _adapter.Calls);
    }

    [Fact]
    public async Task LocalModelsAreListedBeforeSavingButNeverForARemoteKind()
    {
        var useCases = Create();
        await useCases.SaveSettingsAsync(AiSettingsDto.Default with { Enabled = true }, Token);

        var local = await useCases.ListLocalModelsAsync(AiProviderKinds.Ollama, string.Empty, Token);
        var remote = await useCases.ListLocalModelsAsync(AiProviderKinds.Anthropic, string.Empty, Token);
        var elsewhere = await useCases.ListLocalModelsAsync(AiProviderKinds.Ollama, "http://example.com:11434", Token);

        Assert.True(local.IsSuccess);
        Assert.True(remote.IsFailure);
        Assert.True(elsewhere.IsFailure);
        Assert.Equal(1, _adapter.Calls);
    }

    [Theory]
    [InlineData("http://192.168.0.10:11434")]
    [InlineData("https://api.example.com")]
    [InlineData("http://user:pass@localhost:11434")]
    [InlineData("http://localhost:11434?key=1")]
    [InlineData("ftp://localhost")]
    public async Task ALocalProviderOnlyAcceptsThisComputer(string endpoint)
    {
        var saved = await Create().SaveAsync(Request(endpoint), Token);

        Assert.True(saved.IsFailure);
        Assert.Empty(_providers.Items);
    }

    [Fact]
    public async Task TheKeyGoesToTheSecretStoreAndIsDroppedWhenTheAddressChanges()
    {
        var useCases = Create();

        var created = await useCases.SaveAsync(Request("http://localhost:1111", "k-123"), Token);
        var stored = _providers.Items[created.Value.Id];
        var kept = await useCases.SaveAsync(Request("http://localhost:1111", null, created.Value.Id), Token);
        var moved = await useCases.SaveAsync(Request("http://localhost:2222", null, created.Value.Id), Token);

        Assert.True(created.Value.HasKey);
        Assert.DoesNotContain("k-123", stored.ToString(), StringComparison.Ordinal);
        Assert.True(kept.Value.HasKey);
        Assert.False(moved.Value.HasKey);
        Assert.True((await _secrets.AcquireAsync(stored.Secret!, Token)).IsFailure);
    }

    [Fact]
    public async Task TurnedOnItListsTheModelsAndDeletingRemovesTheKey()
    {
        var useCases = Create();
        await useCases.SaveSettingsAsync(new AiSettingsDto(true, false, 10_000), Token);
        var saved = await useCases.SaveAsync(Request("", "k-9"), Token);
        var secret = _providers.Items[saved.Value.Id].Secret!;

        var listed = await useCases.ListModelsAsync(saved.Value.Id, Token);
        await useCases.DeleteAsync(saved.Value.Id, Token);

        Assert.Equal(["m1"], listed.Value);
        Assert.Equal("k-9", _adapter.LastKey);
        Assert.Empty(_providers.Items);
        Assert.True((await _secrets.AcquireAsync(secret, Token)).IsFailure);
    }
}

internal sealed class MemoryAiProviders : IAiProviderRepository
{
    public Dictionary<Guid, StoredAiProvider> Items { get; } = [];

    public Task<Result<IReadOnlyList<StoredAiProvider>>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<StoredAiProvider>>.Success([.. Items.Values]));

    public Task<Result<StoredAiProvider?>> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Result<StoredAiProvider?>.Success(Items.GetValueOrDefault(id)));

    public Task<Result<Unit>> SaveAsync(StoredAiProvider provider, CancellationToken cancellationToken)
    {
        Items[provider.Id] = provider;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        Items.Remove(id);
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FakeAiProvider : IAiProvider
{
    public int Calls { get; private set; }

    public string? LastKey { get; private set; }

    public string Answer { get; set; } = "answer";

    public List<AiChatRequest> Requests { get; } = [];

    public string Kind => AiProviderKinds.Ollama;

    public Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiEndpoint endpoint, CancellationToken cancellationToken)
    {
        Calls++;
        LastKey = endpoint.ApiKey;
        return Task.FromResult(Result<IReadOnlyList<string>>.Success(["m1"]));
    }

    public Task<Result<AiCompletion>> CompleteAsync(AiChatRequest request, IAiTextSink? sink, CancellationToken cancellationToken)
    {
        Calls++;
        Requests.Add(request);
        sink?.Append(Answer);
        return Task.FromResult(Result<AiCompletion>.Success(new AiCompletion(Answer, null, null)));
    }
}

internal sealed class FakeAiRegistry(params IAiProvider[] providers) : IAiProviderRegistry
{
    // A single fake stands for every kind.
    public IAiProvider? Find(string kind) => providers.FirstOrDefault(p => p.Kind == kind) ?? (providers.Length == 1 ? providers[0] : null);
}
