using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Editing, version 2: paste of several cells, binary values and the source table of a result (ADR-MDA-021).</summary>
public sealed class EditV2ViewModelTests
{
    private static async Task<(FakeBackend Backend, SessionWorkspaceViewModel Workspace)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table)];
        backend.Browse = _ =>
        {
            var columns = new BrowseColumnDto[]
            {
                new("id", "INTEGER", true, BrowseValueKind.Integer),
                new("name", "TEXT", false, BrowseValueKind.Text),
                new("age", "INTEGER", false, BrowseValueKind.Integer),
                new("photo", "BLOB", false, BrowseValueKind.Binary),
            };
            var page = new QueryResultPageDto(
                [new("id", "INTEGER", false), new("name", "TEXT", true), new("age", "INTEGER", true), new("photo", "BLOB", true)],
                [[1L, "Ana", 30L, new byte[] { 1, 2 }], [2L, "Bia", 40L, null]], null, false);
            return new DataPageDto(columns, page, null, true, true);
        };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        workspace.Objects[0].IsExpanded = true;
        await workspace.Objects[0].Loading;
        return (backend, workspace);
    }

    private static async Task<TableBrowserViewModel> OpenTableAsync(SessionWorkspaceViewModel workspace)
    {
        workspace.SelectedNode = workspace.Objects[0].Children[0];
        await workspace.OpenDataCommand.ExecuteAsync(null);
        return workspace.Results[0].Browser!;
    }

    [Fact]
    public async Task Paste_PutsOneUpdatePerRowInThePendingList()
    {
        var (_, workspace) = await OpenAsync();
        var browser = await OpenTableAsync(workspace);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];

        var rows = browser.PasteCells("Carla\t31\nDora\t\n", startColumn: 1);

        Assert.Equal(2, rows);
        Assert.Equal(2, browser.Pending.Count);
        Assert.Contains("name=Carla, age=31", browser.Pending[0].Summary, StringComparison.Ordinal);
        Assert.Contains("name=Dora, age=NULL", browser.Pending[1].Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Paste_IsRefusedAsAWhole_WhenItFallsOutsideOrOnAKey()
    {
        var (_, workspace) = await OpenAsync();
        var browser = await OpenTableAsync(workspace);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[1];

        Assert.Equal(0, browser.PasteCells("x\ny\nz", startColumn: 1));
        Assert.Equal(0, browser.PasteCells("9\tx", startColumn: 0));
        Assert.Equal(0, browser.PasteCells("a\tb\tc\td", startColumn: 1));

        Assert.Empty(browser.Pending);
        Assert.True(browser.EditStatusIsError);
    }

    [Fact]
    public async Task Binary_ShowsAsHexadecimal_AndIsEditable()
    {
        var (_, workspace) = await OpenAsync();
        var browser = await OpenTableAsync(workspace);
        workspace.Results[0].SelectedRow = workspace.Results[0].Rows[0];

        browser.DuplicateSelectedCommand.Execute(null);
        var photo = browser.Fields.Single(f => f.Name == "photo");

        Assert.True(photo.IsEditable);
        Assert.Equal("0x0102", photo.Text);
        photo.Text = "0xFF";
        browser.ApplyEditCommand.Execute(null);
        Assert.Contains("photo=0xFF", browser.Pending.Single().Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AResultOfASimpleSelect_IsEditedWhereItIs_AndOthersAreNot()
    {
        var (backend, workspace) = await OpenAsync();
        backend.Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(
            FakeBackend.Summary(new QueryResultPageDto([new("Name", "TEXT", true), new("ID", "INTEGER", false)], [["Ana", 1L]], null, false)));

        workspace.Document.SetText("select * from customers");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var grid = workspace.Results[0];
        Assert.True(grid.CanEditRows);

        grid.SelectedRow = grid.Rows[0];
        grid.CurrentColumn = 0;
        Assert.True(grid.CanEditValue);
        grid.ValueEdit = "Carla";
        grid.ApplyValueCommand.Execute(null);
        var change = Assert.Single(grid.Editor!.Pending);
        Assert.Contains("Name=Carla", change.Summary, StringComparison.OrdinalIgnoreCase);

        // A key column is typed like the others (ADR-MDA-094).
        grid.CurrentColumn = 1;
        Assert.True(grid.CanEditValue);

        // Running again would drop the change.
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.Same(grid, workspace.Results[0]);

        grid.Editor.DiscardAllCommand.Execute(null);
        workspace.Document.SetText("select * from customers c join other o on o.id = c.id");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.All(workspace.Results, r => Assert.False(r.CanEditRows));
    }

    [Fact]
    public async Task Filters_OfAQueryResult_ActOnTheLoadedRows()
    {
        var (backend, workspace) = await OpenAsync();
        backend.Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(
            FakeBackend.Summary(new QueryResultPageDto([new("n", "INTEGER", false)], [[2L], [10L], [1L]], null, false)));
        workspace.Document.SetText("select n from numbers");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var grid = workspace.Results[0];

        var filter = grid.CreateFilter();
        filter.Columns[0].Order = filter.Columns[0].Orders[2];
        filter.Columns[0].Operator = filter.Columns[0].Operators.First(o => o.Value == "Greater");
        filter.Columns[0].Value = "1";
        await filter.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(["10", "2"], grid.Rows.Select(r => r.Cells[0]));

        grid.NextRowCommand.Execute(null);
        Assert.Same(grid.Rows[0], grid.SelectedRow);
        grid.LastRowCommand.Execute(null);
        Assert.Same(grid.Rows[^1], grid.SelectedRow);

        await grid.RemoveFiltersCommand.ExecuteAsync(null);
        Assert.Equal(["2", "10", "1"], grid.Rows.Select(r => r.Cells[0]));
    }

    [Fact]
    public async Task CellMenu_SortsByTheCurrentColumnKeepingTheFilters_AndCopiesNothingForNull()
    {
        var (backend, workspace) = await OpenAsync();
        backend.Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(
            FakeBackend.Summary(new QueryResultPageDto([new("n", "INTEGER", true)], [[2L], [null], [1L]], null, false)));
        workspace.Document.SetText("select n from numbers");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var grid = workspace.Results[0];

        await grid.SortByCurrentColumnAsync(descending: true);
        Assert.Equal([2L, 1L, null], grid.Rows.Select(r => r.Raw![0]));
        await grid.SortByCurrentColumnAsync(descending: false);
        Assert.Equal([null, 1L, 2L], grid.Rows.Select(r => r.Raw![0]));

        grid.SelectedRow = grid.Rows[0];
        Assert.Equal(string.Empty, grid.CopyText);
        grid.SelectedRow = grid.Rows[1];
        Assert.Equal("1", grid.CopyText);
    }

    // A double has about 15 digits: neighbouring identifiers of 19 digits must not be taken for one another.
    [Theory]
    [InlineData("Equals", "9007199254740993", new[] { "9007199254740993" })]
    [InlineData("NotEquals", "9007199254740993", new[] { "9007199254740992" })]
    [InlineData("Less", "9007199254740993", new[] { "9007199254740992" })]
    [InlineData("LessOrEqual", "9007199254740992", new[] { "9007199254740992" })]
    [InlineData("StartsWith", "9007", new[] { "9007199254740992", "9007199254740993" })]
    [InlineData("IsNotNull", "", new[] { "9007199254740992", "9007199254740993" })]
    public async Task Filters_OfAQueryResult_CompareLongNumbersExactly_AndLeaveNullsOut(string operation, string typed, string[] expected)
    {
        var (backend, workspace) = await OpenAsync();
        backend.Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(
            FakeBackend.Summary(new QueryResultPageDto([new("n", "INTEGER", true)], [[9007199254740992L], [9007199254740993L], [null]], null, false)));
        workspace.Document.SetText("select n from numbers");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var grid = workspace.Results[0];

        var filter = grid.CreateFilter();
        filter.Columns[0].Operator = filter.Columns[0].Operators.First(o => o.Value == operation);
        filter.Columns[0].Value = typed;
        await filter.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(expected, grid.Rows.Select(r => r.Cells[0]));
    }
}
