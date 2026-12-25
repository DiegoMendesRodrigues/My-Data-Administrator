using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Contracts.Editor;
using MyDataAdministrator.Application.Editor;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Editor tabs kept between sessions (RF-MDA-025, ADR-MDA-006).</summary>
public sealed class EditorDraftTests
{
    private readonly InMemoryEditorDraftRepository _drafts = new();
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly Guid _connection = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EditorDraftUseCases UseCases() =>
        new(_drafts, new QueryHistorySettingsStore(_preferences), SqlEngine.Detector, _time);

    private static EditorDraftDto Tab(string? text, string? path = null, string title = "Sem título 1") =>
        new(Guid.NewGuid(), title, path, text, 3);

    [Fact]
    public async Task Save_KeepsTextOfUntitledTabsAndOnlyThePathOfFileTabs()
    {
        var untitled = Tab("select 1");
        var file = Tab("ignored", path: @"C:\scripts\a.sql", title: "a.sql");

        var saved = await UseCases().SaveAsync(_connection, null, "sqlite", [untitled, file], Ct);

        Assert.True(saved.IsSuccess);
        Assert.Equal(2, _drafts.Items.Count);
        Assert.Equal("select 1", _drafts.Items[0].SqlText);
        Assert.Null(_drafts.Items[1].SqlText);
        Assert.Equal(@"C:\scripts\a.sql", _drafts.Items[1].FilePath);
        Assert.Equal([0, 1], _drafts.Items.Select(d => d.Order));
        var listed = await UseCases().ListAsync(_connection, null, Ct);
        Assert.Equal(untitled.Id, listed.Value[0].Id);
    }

    [Fact]
    public async Task Save_DropsEmptyHugeAndCredentialTabs()
    {
        var huge = new string('x', EditorDraftDto.MaxTextLength + 1);

        await UseCases().SaveAsync(
            _connection, null, "postgresql", [Tab(""), Tab(huge), Tab("CREATE USER bob PASSWORD 'secret'"), Tab("select 2")], Ct);

        var kept = Assert.Single(_drafts.Items);
        Assert.Equal("select 2", kept.SqlText);
    }

    [Fact]
    public async Task Save_ReplacesWhatWasSaved()
    {
        var first = Tab("select 1");
        await UseCases().SaveAsync(_connection, null, "sqlite", [first, Tab("select 2")], Ct);

        await UseCases().SaveAsync(_connection, null, "sqlite", [first with { SqlText = "select 1 -- edited" }], Ct);

        var kept = Assert.Single(_drafts.Items);
        Assert.Equal(first.Id, kept.Id);
        Assert.Equal("select 1 -- edited", kept.SqlText);
    }

    [Theory]
    [InlineData(QueryHistoryMode.MetadataOnly)]
    [InlineData(QueryHistoryMode.Off)]
    public async Task OutsideFullMode_NothingIsKeptAndWhatExistedIsRemoved(QueryHistoryMode mode)
    {
        await UseCases().SaveAsync(_connection, null, "sqlite", [Tab("select 1")], Ct);
        _preferences.Values[QueryHistorySettingsStore.ModeKey] = mode.ToString();

        await UseCases().SaveAsync(_connection, null, "sqlite", [Tab("select 1")], Ct);

        Assert.Empty(_drafts.Items);
        Assert.Empty((await UseCases().ListAsync(_connection, null, Ct)).Value);
    }

    [Fact]
    public async Task EmptyConnectionId_IsRejected()
    {
        Assert.True((await UseCases().ListAsync(Guid.Empty, null, Ct)).IsFailure);
        Assert.True((await UseCases().SaveAsync(Guid.Empty, null, "sqlite", [], Ct)).IsFailure);
        _ = new ConnectionId(_connection);
    }
}
