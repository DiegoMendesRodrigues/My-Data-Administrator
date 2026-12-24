using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Snippets;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class SqlSnippetUseCasesTests
{
    private readonly InMemorySnippets _repository = new();
    private readonly InMemoryPreferenceRepository _preferences = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlSnippetUseCases Create() => new(
        _repository,
        _preferences,
        new ServiceCollection().AddMdaSql().BuildServiceProvider().GetRequiredService<ISqlCredentialDetector>());

    private static UserSnippet New(string abbreviation, string body = "SELECT 1;", string? dialect = null) =>
        new(Guid.Empty, abbreviation, "d", body, dialect, true);

    [Fact]
    public async Task SavesANewTemplateAndRefusesTheSameAbbreviationForTheSameDialect()
    {
        var useCases = Create();

        var saved = await useCases.SaveAsync(New(" top "), Ct);

        Assert.NotEqual(Guid.Empty, saved.Value.Id);
        Assert.Equal("top", saved.Value.Abbreviation);
        Assert.Equal("snippet.duplicate", (await useCases.SaveAsync(New("TOP"), Ct)).Error!.Code);
        Assert.True((await useCases.SaveAsync(New("top", dialect: "tsql"), Ct)).IsSuccess);
        Assert.True((await useCases.SaveAsync(saved.Value with { Description = "other" }, Ct)).IsSuccess);
    }

    [Theory]
    [InlineData("", "SELECT 1;", "snippet.abbreviation_invalid")]
    [InlineData("a b", "SELECT 1;", "snippet.abbreviation_invalid")]
    [InlineData("a", "   ", "snippet.body_invalid")]
    [InlineData("a", "CREATE USER x IDENTIFIED BY 'y';", "snippet.credentials")]
    public async Task RefusesAnInvalidTemplate(string abbreviation, string body, string code)
    {
        var result = await Create().SaveAsync(New(abbreviation, body), Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(_repository.Items);
    }

    [Fact]
    public async Task BuiltInTemplatesAreTurnedOffAndOnAgain()
    {
        var useCases = Create();

        await useCases.SetBuiltInEnabledAsync("del", false, Ct);
        await useCases.SetBuiltInEnabledAsync("upd", false, Ct);
        await useCases.SetBuiltInEnabledAsync("del", true, Ct);

        Assert.Equal(["upd"], (await useCases.LoadAsync(Ct)).Value.DisabledBuiltIns);
    }

    [Fact]
    public async Task ExportedTemplatesComeBackAndRepeatedOnesAreSkipped()
    {
        var useCases = Create();
        await useCases.SaveAsync(New("um", "SELECT ${coluna}\nFROM t;", "pgsql"), Ct);
        var file = (await useCases.ExportAsync(Ct)).Value;

        Assert.Equal(new SnippetImportResult(0, 1, 0), Read(await useCases.ImportAsync(file, Ct)));

        _repository.Items.Clear();
        Assert.Equal(new SnippetImportResult(1, 0, 0), Read(await useCases.ImportAsync(file, Ct)));
        var back = Assert.Single(_repository.Items);
        Assert.Equal(("um", "SELECT ${coluna}\nFROM t;", "pgsql"), (back.Abbreviation, back.Body, back.Dialect));
    }

    [Fact]
    public async Task ImportingCountsTheRefusedEntriesAndRejectsAnotherKindOfFile()
    {
        var useCases = Create();

        var result = await useCases.ImportAsync("""{"formatVersion":1,"snippets":[null,{"abbreviation":"a b","body":"x"},{"abbreviation":"ok","body":"SELECT 1;"}]}""", Ct);

        Assert.Equal(new SnippetImportResult(1, 0, 2), Read(result));
        Assert.Equal("snippet.file_invalid", (await useCases.ImportAsync("SELECT 1;", Ct)).Error!.Code);
        Assert.Equal("snippet.file_invalid", (await useCases.ImportAsync("""{"formatVersion":9,"snippets":[]}""", Ct)).Error!.Code);
    }

    private static SnippetImportResult Read(Result<MyDataAdministrator.Application.Abstractions.UseCases.SnippetImportResult> result) =>
        new(result.Value.Imported, result.Value.Skipped, result.Value.Invalid);

    private sealed record SnippetImportResult(int Imported, int Skipped, int Invalid);

    private sealed class InMemorySnippets : ISqlSnippetRepository
    {
        public List<UserSnippet> Items { get; } = [];

        public Task<Result<IReadOnlyList<UserSnippet>>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<UserSnippet>>.Success([.. Items]));

        public Task<Result<Unit>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken)
        {
            Items.RemoveAll(s => s.Id == snippet.Id);
            Items.Add(snippet);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            Items.RemoveAll(s => s.Id == id);
            return Task.FromResult(Result.Success());
        }
    }
}
