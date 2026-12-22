using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;
using static MyDataAdministrator.UI.Tests.ShellAndPagesTests;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Sprint 9: connection management (RF-MDA-001, RF-MDA-002) and explorer (RF-MDA-011).</summary>
public sealed class ConnectionManagementViewModelTests
{
    private static ConnectionProfileDto Pg(string name, string environment = "Production", string? group = null, bool secret = true) =>
        new(Guid.NewGuid(), name, "pg", environment, "UsernamePassword", "db:5432", "sales", "ana", false, true, 20, secret, group);

    [Fact]
    public async Task List_GroupsConnectionsUngroupedLastAndFilters()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales", group: "Vendas"), Pg("Local", "Local"), Pg("Stock", "Staging", "Estoque")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(["Estoque", "Vendas", Strings.ConnectionsUngrouped], connections.Groups.Select(g => g.Header));
        var sales = connections.Groups[1].Items.Single();
        Assert.True(sales.IsProduction);
        Assert.Equal(Strings.EnvironmentProduction, sales.EnvironmentLabel);
        Assert.True(connections.Groups[2].Items.Single().IsDevelopment);
        Assert.True(connections.Groups[0].Items.Single().IsStaging);

        connections.Filter = "estoq";
        Assert.Equal("Stock", connections.Groups.Single().Items.Single().Name);

        connections.Filter = "nothing-like-this";
        Assert.Empty(connections.Groups);
        Assert.True(connections.HasNoMatch);
    }

    [Fact]
    public async Task Edit_PrefillsFormLocksConnectorAndKeepsSecretWhenBlank()
    {
        var profile = Pg("Sales", group: "Vendas");
        var backend = new FakeBackend { Connections = [profile] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        Assert.True(editor.IsEditMode);
        Assert.False(editor.CanChooseConnector);
        Assert.Equal(Strings.EditorEditTitle, editor.TitleText);
        Assert.Equal(("Sales", "pg", "Production", "UsernamePassword", "db", "5432", "Vendas"),
            (editor.Name, editor.SelectedConnector!.Value, editor.SelectedEnvironment.Value, editor.SelectedAuthentication!.Value, editor.Endpoint, editor.Port, editor.Group));
        Assert.Equal(Strings.EditorKeepSecretHint, editor.SecretHintText);

        editor.Name = "Sales EU";
        editor.Group = "Europa";
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal((profile.Id, "Sales EU", "Europa", SecretUpdate.Keep, (string?)null), (request.Id, request.Name, request.Group, request.Secret, request.SecretValue));
        Assert.Null(connections.Editor);
        Assert.Equal("Europa", connections.Groups.Single().Header);
    }

    [Theory]
    [InlineData("new-pass", false, SecretUpdate.Replace)]
    [InlineData("", true, SecretUpdate.Clear)]
    public async Task Edit_ReplacesOrClearsTheSecret(string secret, bool clear, SecretUpdate expected)
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        editor.Secret = secret;
        editor.ClearSecret = clear;
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal(expected, request.Secret);
        Assert.Equal(secret.Length > 0 ? secret : null, request.SecretValue);
        Assert.Equal(string.Empty, editor.Secret);
    }

    [Fact]
    public async Task Duplicate_UsesCopyNameAndRefreshes()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        await connections.Connections[0].DuplicateCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Format(Strings.ConnectionsCopyName, "Sales"), Assert.Single(backend.Duplicated).Name);
        Assert.Equal(2, connections.Connections.Count);
    }

    [Fact]
    public async Task Delete_AsksForConfirmationNamingTheTarget()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        var item = connections.Connections[0];

        item.DeleteCommand.Execute(null);
        Assert.True(item.IsConfirmingDelete);
        Assert.Empty(backend.Deleted);
        Assert.Contains("Sales", item.DeleteConfirmText, StringComparison.Ordinal);
        Assert.Contains(Strings.EnvironmentProduction, item.DeleteConfirmText, StringComparison.Ordinal);

        item.CancelDeleteCommand.Execute(null);
        Assert.False(item.IsConfirmingDelete);
        Assert.Empty(backend.Deleted);

        item.DeleteCommand.Execute(null);
        await item.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.Single(backend.Deleted);
        Assert.Empty(connections.Connections);
    }

    [Fact]
    public async Task Delete_FailureIsShownOnTheItem()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")], DeleteError = Error.Conflict("connection.in_use", "Close the sessions.") };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        var item = connections.Connections[0];

        item.DeleteCommand.Execute(null);
        await item.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.True(item.StatusIsError);
        Assert.Equal(Strings.Format(Strings.ConnectionsDeleteFailed, "Close the sessions."), item.Status);
        Assert.Single(connections.Connections);
    }

    private static async Task<SessionWorkspaceViewModel> WorkspaceAsync(FakeBackend backend)
    {
        backend.Connections.Add(Dto("Vendas"));
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return workspace;
    }

    private static FakeBackend TreeBackend()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema), FakeBackend.Object("schema/audit", "audit", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table), FakeBackend.Object("table/main/orders", "orders", DatabaseObjectKind.Table)];
        backend.Metadata["table/main/customers"] = [FakeBackend.Object("column/main/customers/id", "id", DatabaseObjectKind.Column, "INTEGER", pk: true)];
        return backend;
    }

    [Fact]
    public async Task Explorer_FilterShowsMatchesAndTheirAncestors()
    {
        var workspace = await WorkspaceAsync(TreeBackend());
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;

        workspace.ObjectFilter = "cust";

        Assert.True(main.IsVisible);
        Assert.False(workspace.Objects[1].IsVisible);
        Assert.Equal([true, false], main.Children.Select(c => c.IsVisible));

        workspace.ObjectFilter = "main";
        Assert.All(main.Children, c => Assert.True(c.IsVisible));

        workspace.ObjectFilter = string.Empty;
        Assert.All(workspace.Objects, o => Assert.True(o.IsVisible));
    }

    [Fact]
    public async Task Explorer_ShowsPropertiesAndDdlThatCanGoToTheEditor()
    {
        var workspace = await WorkspaceAsync(TreeBackend());
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        var customers = main.Children[0];
        customers.IsExpanded = true;
        await customers.Loading;

        Assert.False(workspace.ShowDdlCommand.CanExecute(null));
        workspace.SelectedNode = customers.Children[0];

        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyDataType && p.Value == "INTEGER");
        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyPrimaryKey && p.Value == Strings.PropertyYes);
        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyId && p.Value == "column/main/customers/id");

        workspace.SelectedNode = customers;
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal("CREATE TABLE table/main/customers;", workspace.Ddl);

        workspace.CopyDdlToEditorCommand.Execute(null);
        Assert.Equal(workspace.Ddl, workspace.Document.GetText());

        workspace.SelectedNode = main;
        Assert.Null(workspace.Ddl);
    }

    [Fact]
    public async Task Explorer_DistinguishesUnsupportedDdlFromFailure()
    {
        var backend = TreeBackend();
        var workspace = await WorkspaceAsync(backend);
        workspace.SelectedNode = workspace.Objects[0];

        backend.CreateScript = _ => Error.Unsupported("capability.unsupported", "No.");
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal(Strings.WorkspaceDdlUnsupported, workspace.DdlMessage);

        backend.CreateScript = _ => Error.Forbidden("x.denied", "Permission denied.");
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format(Strings.WorkspaceDdlFailed, "Permission denied."), workspace.DdlMessage);
        Assert.Null(workspace.Ddl);
    }

    internal static MyDataAdministrator.Application.Contracts.Browsing.DataPageDto Page(bool more, object? nextKey = null, bool keyset = true)
    {
        var columns = new MyDataAdministrator.Application.Contracts.Browsing.BrowseColumnDto[]
        {
            new("id", "INTEGER", true, MyDataAdministrator.Application.Abstractions.Connectors.BrowseValueKind.Integer),
            new("name", "TEXT", false, MyDataAdministrator.Application.Abstractions.Connectors.BrowseValueKind.Text),
        };
        var page = new MyDataAdministrator.Application.Contracts.Queries.QueryResultPageDto(
            [new("id", "INTEGER", false), new("name", "TEXT", true)], [[1L, "Ana"], [2L, "Bia"]], null, more);
        return new(columns, page, nextKey is null ? null : [nextKey], keyset, true);
    }

    [Fact]
    public async Task OpenData_ShowsAPageAndPagesByKeyBothWays()
    {
        var backend = TreeBackend();
        var workspace = await WorkspaceAsync(backend);
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        var customers = main.Children[0];

        Assert.False(workspace.OpenDataCommand.CanExecute(null));
        workspace.SelectedNode = customers;
        Assert.True(workspace.OpenDataCommand.CanExecute(null));
        workspace.SelectedNode = customers.Children.Count > 0 ? customers.Children[0] : customers;
        workspace.SelectedNode = customers;

        backend.Browse = request => request.AfterKey is null
            ? Page(more: true, nextKey: 2L)
            : Page(more: false);
        await workspace.OpenDataCommand.ExecuteAsync(null);

        var grid = Assert.Single(workspace.Results);
        var browser = grid.Browser!;
        Assert.Equal(["id", "name"], grid.Columns);
        Assert.Equal(["Ana", "Bia"], grid.Rows.Select(r => r.Cells[1]));
        Assert.True(browser.NextCommand.CanExecute(null));
        Assert.False(browser.PreviousCommand.CanExecute(null));
        Assert.Equal(["id", "name"], browser.FilterColumns.Select(c => c.Value));

        await browser.NextCommand.ExecuteAsync(null);
        Assert.Equal([2L], backend.BrowseRequests[^1].AfterKey);
        Assert.Equal(0, backend.BrowseRequests[^1].Offset);
        Assert.False(browser.NextCommand.CanExecute(null));
        Assert.True(browser.PreviousCommand.CanExecute(null));

        await browser.PreviousCommand.ExecuteAsync(null);
        Assert.Null(backend.BrowseRequests[^1].AfterKey);
    }

    [Fact]
    public async Task OpenData_SortAndFilterGoToTheServerAndRestartPaging()
    {
        var backend = TreeBackend();
        backend.Browse = _ => Page(more: false, keyset: false);
        var workspace = await WorkspaceAsync(backend);
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        workspace.SelectedNode = main.Children[0];
        await workspace.OpenDataCommand.ExecuteAsync(null);
        var browser = workspace.Results[0].Browser!;

        await browser.SortCommand.ExecuteAsync("name");
        Assert.Equal([new MyDataAdministrator.Application.Abstractions.Connectors.BrowseSort("name", false)], backend.BrowseRequests[^1].Sort);
        await browser.SortCommand.ExecuteAsync("name");
        Assert.True(backend.BrowseRequests[^1].Sort[0].Descending);
        await browser.SortCommand.ExecuteAsync("name");
        Assert.Empty(backend.BrowseRequests[^1].Sort);

        browser.SelectedFilterColumn = browser.FilterColumns[1];
        browser.SelectedOperator = browser.Operators.First(o => o.Value == nameof(MyDataAdministrator.Application.Abstractions.Connectors.BrowseOperator.Contains));
        browser.FilterValue = "an";
        await browser.ApplyCommand.ExecuteAsync(null);
        var filter = Assert.Single(backend.BrowseRequests[^1].Filters);
        Assert.Equal(("name", "an"), (filter.Column, filter.Value));
        Assert.Equal(0, backend.BrowseRequests[^1].Offset);

        await browser.ClearCommand.ExecuteAsync(null);
        Assert.Empty(backend.BrowseRequests[^1].Filters);
    }

    [Fact]
    public async Task OpenData_AFailureIsShown_AndTheGridCanBeClosed()
    {
        var backend = TreeBackend();
        backend.Browse = _ => Error.Forbidden("db.denied", "Permission denied.");
        var workspace = await WorkspaceAsync(backend);
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        workspace.SelectedNode = main.Children[0];

        await workspace.OpenDataCommand.ExecuteAsync(null);

        var browser = workspace.Results[0].Browser!;
        Assert.True(browser.StatusIsError);
        Assert.Equal(Strings.Format(Strings.BrowseFailed, "Permission denied."), browser.Status);

        browser.CloseCommand.Execute(null);
        Assert.Empty(workspace.Results);
    }

    private static async Task<(FakeBackend Backend, MyDataAdministrator.Presentation.ViewModels.Workspaces.SessionWorkspaceViewModel Workspace, MyDataAdministrator.Presentation.ViewModels.Workspaces.TableBrowserViewModel Browser)> OpenEditableAsync()
    {
        var backend = TreeBackend();
        backend.Browse = _ => Page(more: false);
        var workspace = await WorkspaceAsync(backend);
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        workspace.SelectedNode = main.Children[0];
        await workspace.OpenDataCommand.ExecuteAsync(null);
        return (backend, workspace, workspace.Results[0].Browser!);
    }

    [Fact]
    public async Task Edit_CollectsChanges_SavesOnce_AndReloads()
    {
        var (backend, workspace, browser) = await OpenEditableAsync();
        Assert.True(browser.CanEdit);

        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];
        browser.EditSelectedCommand.Execute(null);
        Assert.True(browser.IsEditing);
        Assert.False(browser.Fields[0].IsEditable);
        browser.Fields[1].Text = "Ana Maria";
        browser.ApplyEditCommand.Execute(null);
        browser.NewRowCommand.Execute(null);
        browser.Fields[1].Text = "Caio";
        browser.ApplyEditCommand.Execute(null);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[1];
        browser.DeleteSelectedCommand.Execute(null);

        Assert.Equal(3, browser.Pending.Count);
        Assert.False(browser.NextCommand.CanExecute(null));
        var loads = backend.BrowseRequests.Count;
        await browser.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(loads, backend.BrowseRequests.Count);

        await browser.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.EditRequests);
        Assert.Equal(
            [MyDataAdministrator.Application.Contracts.Editing.RowChangeKind.Update, MyDataAdministrator.Application.Contracts.Editing.RowChangeKind.Insert, MyDataAdministrator.Application.Contracts.Editing.RowChangeKind.Delete],
            request.Changes.Select(c => c.Kind));
        Assert.Equal([1L], request.Changes[0].Key);
        Assert.Equal(("name", "Ana Maria"), Assert.Single(request.Changes[0].Values) is { } v ? (v.Column, v.Text) : default);
        Assert.Equal(["name"], request.Changes[1].Values.Select(c => c.Column));
        Assert.Empty(browser.Pending);
        Assert.True(backend.BrowseRequests.Count > loads);
    }

    [Fact]
    public async Task Edit_AskingForConfirmation_ThenConfirmingSendsTheToken()
    {
        var (backend, workspace, browser) = await OpenEditableAsync();
        var asked = new MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto("tok", "main.t", "Write", false, true, DateTimeOffset.UtcNow.AddMinutes(2));
        backend.ApplyChanges = request => request.ConfirmationToken is null
            ? new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(false, 0, true, "query.confirmation_required", "x", null, asked)
            : new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(true, 1, true, null, null, null, null);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];
        browser.DeleteSelectedCommand.Execute(null);

        await browser.SaveCommand.ExecuteAsync(null);
        Assert.NotNull(browser.Confirmation);
        Assert.Single(backend.EditRequests);
        Assert.Single(browser.Pending);

        await browser.ConfirmSaveCommand.ExecuteAsync(null);
        Assert.Equal("tok", backend.EditRequests[^1].ConfirmationToken);
        Assert.Null(browser.Confirmation);
        Assert.Empty(browser.Pending);
    }

    [Fact]
    public async Task Edit_SavingTheForm_WritesAtOnce()
    {
        var (backend, workspace, browser) = await OpenEditableAsync();
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];
        browser.EditSelectedCommand.Execute(null);
        browser.Fields[1].Text = "Ana Maria";

        await browser.SaveEditCommand.ExecuteAsync(null);

        Assert.Single(backend.EditRequests);
        Assert.False(browser.IsEditing);
        Assert.False(browser.IsSaving);
        Assert.Empty(browser.Pending);
    }

    [Fact]
    public async Task Edit_DeletingNow_AnswersTheConfirmation_AndKeepsTheOtherChanges()
    {
        var (backend, workspace, browser) = await OpenEditableAsync();
        var asked = new MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto("tok", "main.t", "Destructive", false, true, DateTimeOffset.UtcNow.AddMinutes(2));
        backend.ApplyChanges = request => request.ConfirmationToken is null
            ? new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(false, 0, true, "query.confirmation_required", "x", null, asked)
            : new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(true, 1, true, null, null, null, null);
        browser.NewRowCommand.Execute(null);
        browser.Fields[1].Text = "Caio";
        browser.ApplyEditCommand.Execute(null);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[1];

        await browser.DeleteSelectedNowCommand.ExecuteAsync(null);

        Assert.Equal("tok", backend.EditRequests[^1].ConfirmationToken);
        Assert.Equal(MyDataAdministrator.Application.Contracts.Editing.RowChangeKind.Delete, Assert.Single(backend.EditRequests[^1].Changes).Kind);
        Assert.Null(browser.Confirmation);
        Assert.Single(browser.Pending);
    }

    [Fact]
    public async Task Edit_AFailureKeepsThePendingChanges_AndDiscardEmptiesThem()
    {
        var (backend, workspace, browser) = await OpenEditableAsync();
        backend.ApplyChanges = _ => new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(false, 0, true, "data.row_not_matched", "gone", 0, null);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];
        browser.DeleteSelectedCommand.Execute(null);

        await browser.SaveCommand.ExecuteAsync(null);

        Assert.True(browser.EditStatusIsError);
        Assert.Single(browser.Pending);
        browser.DiscardAllCommand.Execute(null);
        Assert.Empty(browser.Pending);
    }
}
