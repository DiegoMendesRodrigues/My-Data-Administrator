using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;
using static MyDataAdministrator.UI.Tests.ShellAndPagesTests;

namespace MyDataAdministrator.UI.Tests;

public sealed class VerticalFlowViewModelTests
{
    private static QueryResultPageDto Page(bool hasMore = false) =>
        new([new QueryColumnDto("id", "INTEGER", null), new QueryColumnDto("name", "TEXT", null)],
            [[1L, "Ana"], [2L, null]], null, hasMore);

    private static async Task<(SessionWorkspaceViewModel Workspace, FakeBackend Backend, ConnectionsViewModel Connections)> OpenWorkspaceAsync(
        FakeBackend? backend = null)
    {
        backend ??= new FakeBackend();
        backend.Connections.Add(Dto("Vendas", readOnly: true));
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return (workspace, backend, connections);
    }

    [Fact]
    public async Task Editor_ValidatesBeforeSaving()
    {
        var backend = new FakeBackend();
        var connections = Build(backend).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Strings.EditorNameRequired, editor.Message);

        editor.Name = "Local";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Strings.EditorEndpointRequired, editor.Message);
        Assert.Empty(backend.Created);
    }

    [Fact]
    public async Task Editor_OffersConnectorAuthenticationsAndHidesCredentialsWhenNone()
    {
        var connections = Build(new FakeBackend()).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        Assert.Equal(["PostgreSQL", "SQLite"], editor.Connectors.Select(c => c.Label).Order());
        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "sqlite");
        Assert.Equal("None", Assert.Single(editor.Authentications).Value);
        Assert.False(editor.ShowCredentials);

        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "pg");
        Assert.Equal(["UsernamePassword", "Integrated"], editor.Authentications.Select(a => a.Value));
        Assert.True(editor.ShowCredentials);
        Assert.Equal(Strings.EnvironmentLocal, editor.SelectedEnvironment.Label);
    }

    [Fact]
    public async Task Editor_BrowseFillsPathAndName_SaveCreatesAndRefreshes()
    {
        var backend = new FakeBackend();
        var files = new FakeFileDialog { NextPath = Path.Combine("data", "vendas.db") };
        var connections = Build(backend, files).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;
        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "sqlite");

        await editor.BrowseCommand.ExecuteAsync(null);
        editor.ReadOnly = true;
        editor.Secret = "ignored-without-credentials";
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Created);
        Assert.Equal("vendas", request.Name);
        Assert.Equal(Path.Combine("data", "vendas.db"), request.Endpoint);
        Assert.Equal("None", request.Authentication);
        Assert.Null(request.SecretValue);
        Assert.True(request.ReadOnly);
        Assert.False(connections.IsEditing);
        Assert.Equal("vendas", Assert.Single(connections.Connections).Name);
        Assert.Empty(editor.Secret);
    }

    [Fact]
    public async Task Editor_PortIsSeparateFromHost_AndJoinedOnSave()
    {
        var backend = new FakeBackend();
        var connections = Build(backend).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;
        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "pg");
        Assert.True(editor.ShowPort);
        editor.Name = "srv";
        editor.Endpoint = "db.local";
        editor.Port = "6543";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("db.local:6543", Assert.Single(backend.Created).Endpoint);
    }

    [Fact]
    public async Task Editor_InvalidPort_IsRejected_AndFileConnectorsHaveNoPort()
    {
        var backend = new FakeBackend();
        var connections = Build(backend).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;
        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "pg");
        editor.Name = "srv";
        editor.Endpoint = "db.local";
        editor.Port = "70000";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Strings.EditorPortInvalid, editor.Message);
        Assert.Empty(backend.Created);
        editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "sqlite");
        Assert.False(editor.ShowPort);
    }

    [Fact]
    public async Task Editor_SaveFailure_KeepsFormOpenWithMessage()
    {
        var backend = new FakeBackend { CreateError = Error.Validation("secret.store_unavailable", "No keyring.") };
        var connections = Build(backend).Connections;
        await connections.NewConnectionCommand.ExecuteAsync(null);
        var editor = connections.Editor!;
        editor.Name = "x";
        editor.Endpoint = "x.db";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.True(connections.IsEditing);
        Assert.Contains("No keyring.", editor.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_ShowsSuccessOrActionableFailure()
    {
        var backend = new FakeBackend { Connections = [Dto("A")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        var item = connections.Connections[0];

        await item.TestCommand.ExecuteAsync(null);
        Assert.Equal(Strings.ConnectionsTestSucceeded, item.Status);
        Assert.False(item.StatusIsError);
        Assert.False(item.IsTesting);

        backend.TestResult = new Application.Contracts.Connections.ConnectionTestDto(false, null, null, null, "sqlite.file_not_found", "File missing.");
        await item.TestCommand.ExecuteAsync(null);
        Assert.Contains("File missing.", item.Status, StringComparison.Ordinal);
        Assert.True(item.StatusIsError);
    }

    [Fact]
    public async Task BreakLongLines_ReplacesTheTextThroughTheLineBreaker_AndReportsIt()
    {
        var (workspace, _, _) = await OpenWorkspaceAsync(new FakeBackend());
        var tab = workspace.ActiveTab;
        tab.Document.SetText("SELECT 1, 2, 3");

        tab.BreakLongLinesCommand.Execute(null);

        Assert.Equal("SELECT 1,\n2,\n3", tab.Document.GetText());
        Assert.Equal(Strings.Format(Strings.EditorBreakDone, 1, 5), tab.Status);
        Assert.False(tab.StatusIsError);
    }

    [Fact]
    public async Task Open_AddsWorkspaceToNavigationAndLoadsRootObjects()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];

        var (workspace, _, _) = await OpenWorkspaceAsync(backend);

        Assert.Equal("Vendas", workspace.Title);
        Assert.True(workspace.IsReadOnly);
        var main = Assert.Single(workspace.Objects);
        Assert.Equal("main", main.Name);
        Assert.True(Assert.Single(main.Children).IsPlaceholder);
    }

    [Fact]
    public async Task Open_Failure_ShowsStatusOnTheItem()
    {
        var backend = new FakeBackend { OpenError = Error.Conflict("session.limit_reached", "Too many sessions.") };
        backend.Connections.Add(Dto("A"));
        var (shell, connections, _) = Build(backend);
        await connections.RefreshCommand.ExecuteAsync(null);

        await connections.Connections[0].OpenCommand.ExecuteAsync(null);

        Assert.Contains("Too many sessions.", connections.Connections[0].Status, StringComparison.Ordinal);
        Assert.DoesNotContain(shell.NavigationItems, p => p is SessionWorkspaceViewModel);
    }

    [Fact]
    public async Task ExpandingNode_LoadsChildrenOnce()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/t", "t", DatabaseObjectKind.Table)];
        backend.Metadata["table/main/t"] = [FakeBackend.Object("column/main/t/id", "id", DatabaseObjectKind.Column, "INTEGER", pk: true)];
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        var main = workspace.Objects[0];

        main.IsExpanded = true;
        await main.Loading;
        var table = Assert.Single(main.Children);
        table.IsExpanded = true;
        await table.Loading;
        main.IsExpanded = false;
        main.IsExpanded = true;

        var column = Assert.Single(table.Children);
        Assert.Equal("INTEGER PK", column.Detail);
        Assert.Empty(column.Children);
        Assert.Equal(1, backend.MetadataRequests.Count(r => r == "schema/main"));
    }

    [Fact]
    public async Task Completion_AfterATableDot_LoadsItsColumnsOnDemand()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/t", "t", DatabaseObjectKind.Table)];
        backend.Metadata["table/main/t"] = [FakeBackend.Object("column/main/t/id", "id", DatabaseObjectKind.Column, "INTEGER", pk: true)];
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        workspace.Objects[0].IsExpanded = true;
        await workspace.Objects[0].Loading;
        var document = (FakeEditorDocument)workspace.Document;
        document.SetText("SELECT t.");
        document.CaretOffset = 9;
        Assert.DoesNotContain("table/main/t", backend.MetadataRequests);

        var completion = await workspace.GetCompletionAsync(CancellationToken.None);

        Assert.Contains("table/main/t", backend.MetadataRequests);
        var item = Assert.Single(completion!.Items);
        Assert.Equal("id", item.Label);
        Assert.Equal("column", item.Kind);
        Assert.Equal("INTEGER PK", item.Detail);
        Assert.Equal(9, completion.ReplaceStart);
    }

    [Fact]
    public async Task Completion_InsideAString_OffersNothing()
    {
        var (workspace, _, _) = await OpenWorkspaceAsync();
        var document = (FakeEditorDocument)workspace.Document;
        document.SetText("SELECT 'abc");
        document.CaretOffset = 11;

        Assert.Null(await workspace.GetCompletionAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Execute_ShowsResultSetsAndRowCount()
    {
        var backend = new FakeBackend { Execute = (_, _) => Task.FromResult<Result<QueryExecutionSummaryDto>>(FakeBackend.Summary(Page(hasMore: true), Page())) };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        Assert.False(workspace.ExecuteCommand.CanExecute(null));

        workspace.Document.SetText("SELECT id, name FROM customers");
        await workspace.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(2, workspace.Results.Count);
        var grid = workspace.SelectedResult!;
        Assert.Equal(["id", "name"], grid.Columns);
        Assert.Equal(Strings.WorkspaceNull, grid.Rows[1].Cells[1]);
        Assert.True(grid.HasMoreRows);
        Assert.Equal(Strings.Format(Strings.WorkspaceRowsReturned, 2, 12), workspace.Status);
        Assert.False(workspace.StatusIsError);
    }

    [Fact]
    public async Task Execute_WithSelection_RunsOnlyTheSelectedText()
    {
        QueryExecutionRequest? seen = null;
        var backend = new FakeBackend
        {
            Execute = (request, _) =>
            {
                seen = request;
                return Task.FromResult<Result<QueryExecutionSummaryDto>>(FakeBackend.Summary(Page()));
            },
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        var document = (FakeEditorDocument)workspace.Document;
        document.SetText("SELECT 1; SELECT 2;");

        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("SELECT 1; SELECT 2;", seen!.Sql);
        Assert.Equal(QueryExecutionMode.Script, seen.Mode);

        document.Selection = new EditorSelection(10, 9);
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("SELECT 2;", seen!.Sql);
        Assert.Equal(QueryExecutionMode.SelectedText, seen.Mode);
    }

    [Theory]
    [InlineData(0, "SELECT 1")]
    [InlineData(8, "SELECT 1")]
    [InlineData(9, "SELECT 1")]
    [InlineData(10, "SELECT 2")]
    [InlineData(25, "SELECT 3")]
    public async Task ExecuteCurrent_WithoutSelection_RunsTheStatementUnderTheCaret(int caret, string expected)
    {
        QueryExecutionRequest? seen = null;
        var backend = new FakeBackend
        {
            Execute = (request, _) =>
            {
                seen = request;
                return Task.FromResult<Result<QueryExecutionSummaryDto>>(FakeBackend.Summary(Page()));
            },
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        var document = (FakeEditorDocument)workspace.Document;
        document.SetText("SELECT 1; SELECT 2;\nSELECT 3");
        document.CaretOffset = caret;

        await workspace.ExecuteCommand.ExecuteAsync(true);

        Assert.Equal(expected, seen!.Sql);
        Assert.Equal(QueryExecutionMode.CurrentStatement, seen.Mode);
    }

    [Fact]
    public async Task ExecuteCurrent_WithSelection_RunsTheSelection()
    {
        QueryExecutionRequest? seen = null;
        var backend = new FakeBackend
        {
            Execute = (request, _) =>
            {
                seen = request;
                return Task.FromResult<Result<QueryExecutionSummaryDto>>(FakeBackend.Summary(Page()));
            },
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        var document = (FakeEditorDocument)workspace.Document;
        document.SetText("SELECT 1; SELECT 2;");
        document.Selection = new EditorSelection(0, 8);

        await workspace.ExecuteCommand.ExecuteAsync(true);

        Assert.Equal("SELECT 1", seen!.Sql);
        Assert.Equal(QueryExecutionMode.SelectedText, seen.Mode);
    }

    [Fact]
    public async Task Execute_ScriptFailure_KeepsEarlierResultsAndNamesTheStatement()
    {
        var ok = new StatementResultDto(0, 0, 8, true, 1, null, null, null, [Page()]);
        var bad = new StatementResultDto(1, 10, 8, false, 1, null, "x.err", "boom", []);
        var backend = new FakeBackend
        {
            Execute = (_, _) => Task.FromResult<Result<QueryExecutionSummaryDto>>(
                new QueryExecutionSummaryDto(Guid.NewGuid(), false, 3, null, "x.err", "boom", [Page()], [ok, bad])),
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        workspace.Document.SetText("SELECT 1; SELEC 2");

        await workspace.ExecuteCommand.ExecuteAsync(null);

        Assert.Single(workspace.Results);
        Assert.True(workspace.StatusIsError);
        Assert.Equal(Strings.Format(Strings.WorkspaceStatementFailed, 2, "boom"), workspace.Status);
    }

    [Fact]
    public async Task Execute_OnlyWhitespace_DoesNotCallTheUseCase()
    {
        var calls = 0;
        var backend = new FakeBackend
        {
            Execute = (_, _) =>
            {
                calls++;
                return Task.FromResult<Result<QueryExecutionSummaryDto>>(FakeBackend.Summary(Page()));
            },
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        workspace.Document.SetText("  \n ");

        await workspace.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ExecuteCommand_ChangesOnlyWhenTheDocumentEmptiesOrFills()
    {
        var (workspace, _, _) = await OpenWorkspaceAsync();
        var changes = 0;
        workspace.ExecuteCommand.CanExecuteChanged += (_, _) => changes++;
        var document = workspace.Document;

        document.SetText("S");
        document.Replace(1, 0, "E");
        document.Replace(2, 0, "L");
        Assert.Equal(1, changes);
        Assert.True(workspace.ExecuteCommand.CanExecute(null));

        document.SetText(string.Empty);
        Assert.Equal(2, changes);
        Assert.False(workspace.ExecuteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Execute_WithoutResultSets_ReportsRowsAffected()
    {
        var (workspace, _, _) = await OpenWorkspaceAsync();
        workspace.Document.SetText("UPDATE t SET a = 1");

        await workspace.ExecuteCommand.ExecuteAsync(null);

        Assert.Empty(workspace.Results);
        Assert.Equal(Strings.Format(Strings.WorkspaceRowsAffected, 3, 12), workspace.Status);
    }

    [Fact]
    public async Task Execute_FailureAndProviderError_AreShownAsErrors()
    {
        var backend = new FakeBackend
        {
            Execute = (_, _) => Task.FromResult<Result<QueryExecutionSummaryDto>>(Error.Forbidden("query.read_only_violation", "Read-only connection.")),
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        workspace.Document.SetText("DELETE FROM t");

        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.True(workspace.StatusIsError);
        Assert.Contains("Read-only connection.", workspace.Status, StringComparison.Ordinal);

        backend.Execute = (_, _) => Task.FromResult<Result<QueryExecutionSummaryDto>>(
            new QueryExecutionSummaryDto(Guid.NewGuid(), false, 3, null, "sqlite.syntax", "near \"SELEC\": syntax error", []));
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.Contains("syntax error", workspace.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_StopsTheRunningStatement()
    {
        var backend = new FakeBackend
        {
            Execute = async (_, ct) =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }
                catch (OperationCanceledException)
                {
                }

                return Result<QueryExecutionSummaryDto>.Cancelled();
            },
        };
        var (workspace, _, _) = await OpenWorkspaceAsync(backend);
        workspace.Document.SetText("SELECT slow()");

        var running = workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.True(workspace.IsRunning);
        workspace.ExecuteCancelCommand.Execute(null);
        await running;

        Assert.False(workspace.IsRunning);
        Assert.Equal(Strings.WorkspaceCancelled, workspace.Status);
    }

    [Fact]
    public async Task Close_ClosesTheSessionByItsId()
    {
        var (workspace, backend, _) = await OpenWorkspaceAsync();

        await workspace.CloseCommand.ExecuteAsync(null);

        Assert.Equal(workspace.Session.SessionId.Value, Assert.Single(backend.Closed));
    }

    [Fact]
    public async Task Close_ShellNavigatesBackAndDropsTheWorkspace()
    {
        var backend = new FakeBackend { Connections = [Dto("A")] };
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);

        await workspace.CloseCommand.ExecuteAsync(null);

        Assert.Same(shell.ConnectPage, shell.CurrentPage);
        Assert.DoesNotContain(workspace, shell.NavigationItems);
    }

    [Fact]
    public async Task Close_Failure_KeepsWorkspaceOpen()
    {
        var backend = new FakeBackend { CloseError = new Error("x", "Driver failed.", ErrorCategory.Provider) };
        backend.Connections.Add(Dto("A"));
        var (shell, connections, _) = Build(backend);
        await connections.RefreshCommand.ExecuteAsync(null);
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = (SessionWorkspaceViewModel)shell.CurrentPage;

        await workspace.CloseCommand.ExecuteAsync(null);

        Assert.Same(workspace, shell.CurrentPage);
        Assert.Contains("Driver failed.", workspace.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "NULL")]
    [InlineData("a\r\nb", "a b")]
    [InlineData(new byte[] { 0xCA, 0xFE }, "0xCAFE")]
    public void ResultCells_AreFormattedForDisplay(object? value, string expected) =>
        Assert.Equal(expected, ResultGridViewModel.Format(value));

    [Fact]
    public void ResultCells_LongTextIsCut() =>
        Assert.Equal(501, ResultGridViewModel.Format(new string('x', 2000)).Length);
}
