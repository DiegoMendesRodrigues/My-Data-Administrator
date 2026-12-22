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

        browser.EditSelectedCommand.Execute(null);
        var photo = browser.Fields.Single(f => f.Name == "photo");

        Assert.True(photo.IsEditable);
        Assert.Equal("0x0102", photo.Text);
        photo.Text = "0xFF";
        browser.ApplyEditCommand.Execute(null);
        Assert.Contains("photo=0xFF", browser.Pending.Single().Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AResultOfASimpleSelect_OffersTheSourceTable_AndOthersDoNot()
    {
        var (backend, workspace) = await OpenAsync();
        backend.Execute = (_, _) => Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(
            FakeBackend.Summary(new QueryResultPageDto([new("id", "INTEGER", false)], [[1L]], null, false)));

        workspace.Document.SetText("select * from customers");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var grid = workspace.Results[0];
        Assert.NotNull(grid.EditSource);

        grid.EditSource!.Execute(null);
        await Wait.ForAsync(() => workspace.Results.Any(r => r.Browser is not null));
        Assert.Contains(workspace.Results, r => r.Browser is not null);

        workspace.Document.SetText("select * from customers c join other o on o.id = c.id");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Assert.All(workspace.Results.Where(r => r.Browser is null), r => Assert.Null(r.EditSource));
    }
}
