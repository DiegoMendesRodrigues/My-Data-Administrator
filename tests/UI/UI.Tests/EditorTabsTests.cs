using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Editor tabs and script files (RF-MDA-020).</summary>
public sealed class EditorTabsTests
{
    private static async Task<(SessionWorkspaceViewModel Workspace, FakeBackend Backend, FakeScriptFileService Scripts)> OpenAsync(
        FakeBackend? backend = null)
    {
        backend ??= new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var scripts = new FakeScriptFileService();
        var (shell, connections, _) = ShellAndPagesTests.Build(backend, scripts: scripts);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return (workspace, backend, scripts);
    }

    [Fact]
    public async Task StartsWithOneUntitledTab()
    {
        var (workspace, _, _) = await OpenAsync();

        var tab = Assert.Single(workspace.Tabs);
        Assert.Same(tab, workspace.ActiveTab);
        Assert.False(tab.IsDirty);
        Assert.Contains("1", tab.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusBar_ReadsTheTextAgainOnlyWhenTheCaretTextOrTabChanges()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var document = Assert.IsType<FakeEditorDocument>(workspace.Document);
        document.SetText("select 1\nfrom t");
        document.CaretOffset = 11;

        shell.RefreshEditorStatus();
        var position = shell.EditorPosition;
        var reads = document.RangeReads;
        shell.RefreshEditorStatus();
        Assert.Equal(reads, document.RangeReads);
        Assert.Equal(Strings.Format(Strings.StatusPosition, 2, 3), position);

        document.CaretOffset = 3;
        shell.RefreshEditorStatus();
        Assert.Equal(Strings.Format(Strings.StatusPosition, 1, 4), shell.EditorPosition);

        document.SetText("\n\n\n");
        shell.RefreshEditorStatus();
        Assert.Equal(Strings.Format(Strings.StatusPosition, 4, 1), shell.EditorPosition);

        workspace.NewTabCommand.Execute(null);
        shell.RefreshEditorStatus();
        Assert.Equal(Strings.Format(Strings.StatusPosition, 1, 1), shell.EditorPosition);
    }

    [Fact]
    public async Task NewTab_IsActive_AndKeepsItsOwnText()
    {
        var (workspace, _, _) = await OpenAsync();
        workspace.Document.SetText("select 1");

        workspace.NewTabCommand.Execute(null);
        workspace.Document.SetText("select 2");
        workspace.PreviousTabCommand.Execute(null);

        Assert.Equal(2, workspace.Tabs.Count);
        Assert.Equal("select 1", workspace.Document.GetText());
        workspace.NextTabCommand.Execute(null);
        Assert.Equal("select 2", workspace.Document.GetText());
        workspace.NextTabCommand.Execute(null);
        Assert.Equal("select 1", workspace.Document.GetText());
    }

    [Fact]
    public async Task ClosingTheLastTab_LeavesAFreshOne()
    {
        var (workspace, _, _) = await OpenAsync();
        var first = workspace.ActiveTab;

        workspace.CloseTabCommand.Execute(null);

        var tab = Assert.Single(workspace.Tabs);
        Assert.NotSame(first, tab);
    }

    [Fact]
    public async Task ClosingAChangedTab_AsksFirst_AndKeepOpenKeepsIt()
    {
        var (workspace, _, _) = await OpenAsync();
        workspace.Document.SetText("select 1");
        Assert.True(workspace.ActiveTab.IsDirty);

        workspace.CloseTabCommand.Execute(null);

        Assert.True(workspace.HasPendingClose);
        Assert.Contains(workspace.ActiveTab.Name, workspace.PendingCloseText, StringComparison.Ordinal);
        workspace.KeepOpenCommand.Execute(null);
        Assert.False(workspace.HasPendingClose);
        Assert.Equal("select 1", workspace.Document.GetText());
    }

    [Fact]
    public async Task Discard_ClosesTheChangedTab()
    {
        var (workspace, _, _) = await OpenAsync();
        workspace.NewTabCommand.Execute(null);
        workspace.Document.SetText("select 2");

        workspace.CloseTabCommand.Execute(null);
        workspace.DiscardAndCloseCommand.Execute(null);

        Assert.Single(workspace.Tabs);
        Assert.False(workspace.HasPendingClose);
    }

    [Fact]
    public async Task SaveAndClose_WritesTheFileThenClosesTheTab()
    {
        var (workspace, _, scripts) = await OpenAsync();
        var path = Path.Combine(Path.GetTempPath(), "mda-tabs", "a.sql");
        scripts.NextSavePath = path;
        workspace.NewTabCommand.Execute(null);
        workspace.Document.SetText("select 2");

        workspace.CloseTabCommand.Execute(null);
        await workspace.SaveAndCloseCommand.ExecuteAsync(null);

        var written = Assert.Single(scripts.Written);
        Assert.Equal(Path.GetFullPath(path), written.Path);
        Assert.Equal("select 2", written.Text);
        Assert.Single(workspace.Tabs);
        Assert.False(workspace.HasPendingClose);
    }

    [Fact]
    public async Task SaveAndClose_WhenSavingFails_KeepsTheTabAndShowsTheError()
    {
        var (workspace, _, scripts) = await OpenAsync();
        scripts.NextSavePath = Path.Combine(Path.GetTempPath(), "x.sql");
        scripts.WriteError = new BuildingBlocks.Error("script.write_failed", "disk full", BuildingBlocks.ErrorCategory.LocalStorage);
        workspace.Document.SetText("select 1");

        workspace.CloseTabCommand.Execute(null);
        await workspace.SaveAndCloseCommand.ExecuteAsync(null);

        Assert.True(workspace.ActiveTab.IsDirty);
        Assert.True(workspace.ActiveTab.StatusIsError);
        Assert.Contains("disk full", workspace.ActiveTab.Status, StringComparison.Ordinal);
        Assert.True(workspace.HasPendingClose);
    }

    [Fact]
    public async Task Save_OfANamedTab_WritesWithoutAskingAndClearsTheMark()
    {
        var (workspace, _, scripts) = await OpenAsync();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "b.sql"));
        scripts.Files[path] = new ScriptFileContent(path, "select 1", new ScriptEncoding(ScriptEncodingKind.Utf8Bom, "\r\n"), false);
        scripts.NextOpenPath = path;
        await workspace.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal("b.sql", workspace.ActiveTab.Name);
        Assert.False(workspace.ActiveTab.IsDirty);

        workspace.Document.SetText("select 1;");
        Assert.True(workspace.ActiveTab.IsDirty);
        Assert.StartsWith("• ", workspace.ActiveTab.DisplayName, StringComparison.Ordinal);
        await workspace.SaveCommand.ExecuteAsync(null);

        var written = Assert.Single(scripts.Written);
        Assert.Equal(ScriptEncodingKind.Utf8Bom, written.Encoding.Kind);
        Assert.Equal("\r\n", written.Encoding.NewLine);
        Assert.False(workspace.ActiveTab.IsDirty);
    }

    [Fact]
    public async Task OpenFile_ReusesAnEmptyTab_AndShowsAFileThatIsAlreadyOpen()
    {
        var (workspace, _, scripts) = await OpenAsync();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "c.sql"));
        scripts.Files[path] = new ScriptFileContent(path, "select 3", ScriptEncoding.Default, false);
        scripts.NextOpenPath = path;

        await workspace.OpenFileCommand.ExecuteAsync(null);
        Assert.Single(workspace.Tabs);
        Assert.Equal("select 3", workspace.Document.GetText());

        workspace.NewTabCommand.Execute(null);
        await workspace.OpenFileCommand.ExecuteAsync(null);

        Assert.Equal(2, workspace.Tabs.Count);
        Assert.Equal("c.sql", workspace.ActiveTab.Name);
        Assert.Same(workspace.Tabs[0], workspace.ActiveTab);
    }

    [Fact]
    public async Task OpenFile_ThatFellBackToLatin1_WarnsInTheTab()
    {
        var (workspace, _, scripts) = await OpenAsync();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "d.sql"));
        scripts.Files[path] = new ScriptFileContent(path, "select 'é'", new ScriptEncoding(ScriptEncodingKind.Latin1, "\n"), true);
        scripts.NextOpenPath = path;

        await workspace.OpenFileCommand.ExecuteAsync(null);

        Assert.False(workspace.ActiveTab.StatusIsError);
        Assert.Contains("Latin-1", workspace.ActiveTab.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenFile_ThatCannotBeRead_ShowsTheError()
    {
        var (workspace, _, scripts) = await OpenAsync();
        scripts.NextOpenPath = Path.Combine(Path.GetTempPath(), "mda-tabs", "missing.sql");

        await workspace.OpenFileCommand.ExecuteAsync(null);

        Assert.True(workspace.ActiveTab.StatusIsError);
        Assert.Single(workspace.Tabs);
    }

    [Fact]
    public async Task Run_IsDisabledInOtherTabsWhileOneRuns()
    {
        var gate = new TaskCompletionSource();
        var backend = new FakeBackend
        {
            Execute = async (_, _) =>
            {
                await gate.Task;
                return MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>.Success(FakeBackend.Summary());
            },
        };
        var (workspace, _, _) = await OpenAsync(backend);
        var first = workspace.ActiveTab;
        first.Document.SetText("select 1");
        workspace.NewTabCommand.Execute(null);
        var second = workspace.ActiveTab;
        second.Document.SetText("select 2");

        var running = first.ExecuteCommand.ExecuteAsync(null);

        Assert.True(workspace.IsBusy);
        Assert.False(second.ExecuteCommand.CanExecute(null));
        gate.SetResult();
        await running;
        Assert.False(workspace.IsBusy);
        Assert.True(second.ExecuteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Results_BelongToTheirTab()
    {
        var backend = new FakeBackend { Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(FakeBackend.Summary(MakePage())) };
        var (workspace, _, _) = await OpenAsync(backend);
        workspace.Document.SetText("select 1");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.Single(workspace.Results);

        workspace.NewTabCommand.Execute(null);

        Assert.Empty(workspace.Results);
        workspace.PreviousTabCommand.Execute(null);
        Assert.Single(workspace.Results);
    }

    [Fact]
    public async Task Changes_AreSavedAfterTheDelay_AsOneBatchOfTabs()
    {
        var (workspace, backend, scripts) = await OpenAsync();
        workspace.DraftSaveDelay = TimeSpan.FromMilliseconds(30);
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "e.sql"));
        workspace.Document.SetText("select 1");
        workspace.Document.SetText("select 1 from t");
        workspace.NewTabCommand.Execute(null);
        scripts.Files[path] = new ScriptFileContent(path, "select 9", ScriptEncoding.Default, false);
        scripts.NextOpenPath = path;
        await workspace.OpenFileCommand.ExecuteAsync(null);

        await WaitForAsync(() => backend.SavedDrafts.Count > 0 && backend.SavedDrafts[^1].Any(t => t.FilePath == path));

        var last = backend.SavedDrafts[^1];
        Assert.Equal(2, last.Count);
        Assert.Equal("select 1 from t", last[0].SqlText);
        Assert.Null(last[0].FilePath);
        Assert.Equal(path, last[1].FilePath);
        Assert.Null(last[1].SqlText);
    }

    [Fact]
    public async Task Flush_SavesWithoutWaitingForTheDelay()
    {
        var (workspace, backend, _) = await OpenAsync();
        workspace.Document.SetText("select 1");

        await workspace.FlushDraftsAsync();

        Assert.Equal("select 1", Assert.Single(backend.SavedDrafts[^1]).SqlText);
    }

    [Fact]
    public async Task OpeningASession_RestoresTheSavedTabs_AndDropsMissingFiles()
    {
        var backend = new FakeBackend();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "f.sql"));
        var gone = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "gone.sql"));
        var first = Guid.NewGuid();
        backend.Drafts =
        [
            new(first, "Sem título 4", null, "select 1", 0),
            new(Guid.NewGuid(), "f.sql", path, null, 0),
            new(Guid.NewGuid(), "gone.sql", gone, null, 0),
        ];
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var scripts = new FakeScriptFileService();
        scripts.Files[path] = new ScriptFileContent(path, "select 2", ScriptEncoding.Default, false);
        var (shell, connections, _) = ShellAndPagesTests.Build(backend, scripts: scripts);
        shell.CurrentPage = connections;
        await shell.LastNavigation;

        await connections.Connections[0].OpenCommand.ExecuteAsync(null);

        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        Assert.Equal(2, workspace.Tabs.Count);
        Assert.Equal("Sem título 4", workspace.Tabs[0].Name);
        Assert.Equal("select 1", workspace.Tabs[0].Document.GetText());
        Assert.True(workspace.Tabs[0].IsDirty);
        Assert.Equal(first, workspace.Tabs[0].Id);
        Assert.Equal("f.sql", workspace.Tabs[1].Name);
        Assert.Equal("select 2", workspace.Tabs[1].Document.GetText());
        Assert.False(workspace.Tabs[1].IsDirty);
        Assert.Empty(backend.SavedDrafts);
    }

    [Fact]
    public async Task ClosingTheSession_WithChangedTabs_AsksFirst_AndCancelKeepsEverything()
    {
        var (workspace, backend, _) = await OpenAsync();
        workspace.Document.SetText("select 1");

        await workspace.CloseCommand.ExecuteAsync(null);

        Assert.True(workspace.HasPendingSessionClose);
        Assert.Contains("1", workspace.PendingSessionCloseText, StringComparison.Ordinal);
        Assert.Empty(backend.Closed);
        workspace.CancelCloseSessionCommand.Execute(null);
        Assert.False(workspace.HasPendingSessionClose);
        Assert.Empty(backend.Closed);
        Assert.Equal("select 1", workspace.Document.GetText());
    }

    [Fact]
    public async Task ConfirmingTheClose_ClosesTheSession_AndDoesNotKeepTheChangedTabsAsDrafts()
    {
        var (workspace, backend, scripts) = await OpenAsync();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "g.sql"));
        scripts.Files[path] = new ScriptFileContent(path, "select 9", ScriptEncoding.Default, false);
        scripts.NextOpenPath = path;
        await workspace.OpenFileCommand.ExecuteAsync(null);
        workspace.Document.SetText("select 9 -- edited");
        workspace.NewTabCommand.Execute(null);
        workspace.Document.SetText("select 2");
        await workspace.FlushDraftsAsync();

        await workspace.CloseCommand.ExecuteAsync(null);
        Assert.True(workspace.HasPendingSessionClose);
        await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);

        Assert.Single(backend.Closed);
        Assert.False(workspace.HasPendingSessionClose);
        Assert.Empty(backend.SavedDrafts[^1]);
    }

    [Fact]
    public async Task ClosingTheSession_WithoutChanges_ClosesAtOnce_AndKeepsTheFileTabs()
    {
        var (workspace, backend, scripts) = await OpenAsync();
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mda-tabs", "h.sql"));
        scripts.Files[path] = new ScriptFileContent(path, "select 9", ScriptEncoding.Default, false);
        scripts.NextOpenPath = path;
        await workspace.OpenFileCommand.ExecuteAsync(null);

        await workspace.CloseCommand.ExecuteAsync(null);

        Assert.False(workspace.HasPendingSessionClose);
        Assert.Single(backend.Closed);
        Assert.Equal(path, Assert.Single(backend.SavedDrafts[^1]).FilePath);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the draft save.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static MyDataAdministrator.Application.Contracts.Queries.QueryResultPageDto MakePage() =>
        new([new("id", "INTEGER", false)], [[1L]], null, false);
}

/// <summary>Bytes to text and back for script files (RF-MDA-020).</summary>
public sealed class ScriptFileCodecTests
{
    [Fact]
    public void Utf8WithoutBom_RoundTrips()
    {
        var bytes = "select 'é'\n"u8.ToArray();

        var (text, encoding, fellBack) = ScriptFileCodec.Decode(bytes);

        Assert.Equal("select 'é'\n", text);
        Assert.Equal(ScriptEncodingKind.Utf8, encoding.Kind);
        Assert.False(fellBack);
        Assert.Equal(bytes, ScriptFileCodec.Encode(text, encoding));
    }

    [Fact]
    public void Bom_IsKept()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "select 1"u8];

        var (text, encoding, _) = ScriptFileCodec.Decode(bytes);

        Assert.Equal("select 1", text);
        Assert.Equal(ScriptEncodingKind.Utf8Bom, encoding.Kind);
        Assert.Equal(bytes, ScriptFileCodec.Encode(text, encoding));
    }

    [Fact]
    public void InvalidUtf8_IsReadAsLatin1AndWrittenBackTheSameWay()
    {
        byte[] bytes = [.. "select '"u8, 0xE9, .. "'"u8];

        var (text, encoding, fellBack) = ScriptFileCodec.Decode(bytes);

        Assert.True(fellBack);
        Assert.Equal("select 'é'", text);
        Assert.Equal(ScriptEncodingKind.Latin1, encoding.Kind);
        Assert.Equal(bytes, ScriptFileCodec.Encode(text, encoding));
    }

    [Theory]
    [InlineData("a\r\nb\r\nc", "\r\n")]
    [InlineData("a\nb\nc", "\n")]
    [InlineData("a\r\nb\nc\r\n", "\r\n")]
    public void DominantLineEnding_IsDetected_AndAppliedOnSave(string text, string expected)
    {
        var (decoded, encoding, _) = ScriptFileCodec.Decode(System.Text.Encoding.UTF8.GetBytes(text));

        Assert.Equal(expected, encoding.NewLine);
        var saved = System.Text.Encoding.UTF8.GetString(ScriptFileCodec.Encode(decoded + "\nd", encoding));
        Assert.DoesNotContain('\n', saved.Replace(expected, string.Empty, StringComparison.Ordinal));
        Assert.DoesNotContain('\r', saved.Replace(expected, string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Store_WritesAtomicallyAndReadsBack()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mda-store", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "a.sql");
            var ct = TestContext.Current.CancellationToken;

            var written = await ScriptFileStore.WriteAsync(path, "select 1\nfrom t", new ScriptEncoding(ScriptEncodingKind.Utf8Bom, "\r\n"), ct);
            var read = await ScriptFileStore.ReadAsync(path, ct);

            Assert.True(written.IsSuccess);
            Assert.Equal("select 1\r\nfrom t", read.Value.Text);
            Assert.Equal(ScriptEncodingKind.Utf8Bom, read.Value.Encoding.Kind);
            Assert.Empty(Directory.GetFiles(directory, "*.mda-tmp"));
            Assert.True((await ScriptFileStore.ReadAsync(Path.Combine(directory, "none.sql"), ct)).IsFailure);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
