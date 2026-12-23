using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.History;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The SQL history page (RF-MDA-025, ADR-MDA-006).</summary>
public sealed class QueryHistoryViewModelTests
{
    private static QueryHistoryEntryDto Entry(Guid? connection, string? sql, string outcome = "Succeeded", int minutesAgo = 0) =>
        new(Guid.NewGuid(), connection, "sqlite", sql, false, 1, outcome, 5, null, null, DateTimeOffset.UtcNow.AddMinutes(-minutesAgo));

    private static async Task<(QueryHistoryViewModel History, FakeBackend Backend, Guid ConnectionId)> OpenAsync(
        params string?[] texts)
    {
        var backend = new FakeBackend();
        var profile = ShellAndPagesTests.Dto("Vendas");
        backend.Connections.Add(profile);
        foreach (var text in texts)
        {
            backend.History.Add(Entry(profile.Id, text));
        }

        var (_, _, workspaces) = ShellAndPagesTests.Build(backend);
        var history = new QueryHistoryViewModel(new FakeRunner(backend), workspaces);
        await history.OnNavigatedToAsync();
        return (history, backend, profile.Id);
    }

    [Fact]
    public async Task Paging_ShowsFiftyAtATime_AndRefillsAfterDeleting()
    {
        var (history, backend, _) = await OpenAsync([.. Enumerable.Range(0, 51).Select(i => (string?)("select " + i))]);

        Assert.Equal(50, history.Entries.Count);
        Assert.True(history.HasNextPage);
        Assert.False(history.PreviousPageCommand.CanExecute(null));

        await history.NextPageCommand.ExecuteAsync(null);
        Assert.Single(history.Entries);
        Assert.Equal(2, history.PageNumber);

        backend.History.RemoveAt(50);
        await history.Entries[0].DeleteCommand.ExecuteAsync(null);
        Assert.Equal(1, history.PageNumber);
        Assert.Equal(50, history.Entries.Count);
        Assert.False(history.HasPaging);
    }

    [Fact]
    public async Task Navigating_ListsEntriesWithTheConnectionName_AndSettings()
    {
        var (history, backend, _) = await OpenAsync("select 1\nfrom t", null);
        backend.HistorySettings = new QueryHistorySettingsDto("MetadataOnly", 30, 500);
        await history.OnNavigatedToAsync();

        Assert.Equal(2, history.Entries.Count);
        Assert.Equal("Vendas", history.Entries[0].ConnectionName);
        Assert.Equal("select 1", history.Entries[0].Preview);
        Assert.Equal(Strings.HistoryTextNotKept, history.Entries[1].Preview);
        Assert.False(history.Entries[1].OpenCommand.CanExecute(null));
        Assert.Equal("MetadataOnly", history.SelectedMode!.Value);
        Assert.Equal(Strings.HistoryModeMetadataOnlyHelp, history.ModeHelp);
        Assert.Equal(30, history.RetentionDays);
    }

    [Fact]
    public async Task Filter_ShowsOnlyTheSelectedConnection()
    {
        var (history, backend, _) = await OpenAsync("select 1");
        backend.History.Add(Entry(Guid.NewGuid(), "select 2"));
        await history.OnNavigatedToAsync();
        Assert.Equal(2, history.Entries.Count);
        Assert.Equal(Strings.HistoryDeletedConnection, history.Entries[1].ConnectionName);

        history.SelectedConnection = history.ConnectionChoices.Single(c => c.Label == "Vendas");
        await Wait.ForAsync(() => history.Entries.Count == 1);

        Assert.Single(history.Entries);
    }

    [Fact]
    public async Task Delete_RemovesTheEntry()
    {
        var (history, backend, _) = await OpenAsync("select 1", "select 2");

        await history.Entries[0].DeleteCommand.ExecuteAsync(null);

        Assert.Single(history.Entries);
        Assert.Single(backend.History);
    }

    [Fact]
    public async Task Clear_AsksFirst_ThenRemovesTheEntriesOfTheSelection()
    {
        var (history, backend, _) = await OpenAsync("select 1", "select 2");

        history.AskClearCommand.Execute(null);
        Assert.True(history.IsConfirmingClear);
        Assert.Equal(2, backend.History.Count);

        await history.ConfirmClearCommand.ExecuteAsync(null);

        Assert.False(history.IsConfirmingClear);
        Assert.Empty(backend.History);
        Assert.Empty(history.Entries);
        Assert.Equal(Strings.Format(Strings.HistoryCleared, 2), history.Status);
    }

    [Fact]
    public async Task Clear_CanBeCancelled()
    {
        var (history, backend, _) = await OpenAsync("select 1");

        history.AskClearCommand.Execute(null);
        history.CancelClearCommand.Execute(null);

        Assert.False(history.IsConfirmingClear);
        Assert.Single(backend.History);
    }

    [Fact]
    public async Task SaveSettings_SendsModeAndLimits()
    {
        var (history, backend, _) = await OpenAsync();
        history.SelectedMode = history.Modes.Single(m => m.Value == "Off");
        history.RetentionDays = 7;
        history.MaxEntries = 200;

        await history.SaveSettingsCommand.ExecuteAsync(null);

        Assert.Equal(new QueryHistorySettingsDto("Off", 7, 200), backend.SavedHistorySettings);
        Assert.Equal(Strings.HistorySaved, history.Status);
    }

    [Fact]
    public async Task Open_WithoutASession_ExplainsAndChangesNothing()
    {
        var (history, _, _) = await OpenAsync("select 1");

        history.Entries[0].OpenCommand.Execute(null);

        Assert.True(history.StatusIsError);
        Assert.Equal(Strings.Format(Strings.HistoryNoSession, "Vendas"), history.Status);
    }

    [Fact]
    public async Task Open_WithASession_OpensTheTextInANewTabWithoutRunningIt()
    {
        var backend = new FakeBackend();
        var profile = ShellAndPagesTests.Dto("Vendas");
        backend.Connections.Add(profile);
        backend.History.Add(Entry(profile.Id, "select 2"));
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        workspace.Document.SetText("select 1");
        var history = new QueryHistoryViewModel(new FakeRunner(backend), workspaces);
        shell.CurrentPage = history;
        await shell.LastNavigation;
        var executed = 0;
        backend.Execute = (_, _) =>
        {
            executed++;
            return Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(FakeBackend.Summary());
        };

        history.Entries[0].OpenCommand.Execute(null);

        Assert.Equal(2, workspace.Tabs.Count);
        Assert.Equal("select 1", workspace.Tabs[0].Document.GetText());
        Assert.Equal("select 2", workspace.ActiveTab.Document.GetText());
        Assert.True(workspace.ActiveTab.IsDirty);
        Assert.Same(workspace, shell.CurrentPage);
        Assert.Equal(0, executed);
    }
}
