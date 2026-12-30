using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Export of a table or a result from the grid (RF-MDA-031, ADR-MDA-019).</summary>
public sealed class ExportViewModelTests
{
    private static async Task<(SessionWorkspaceViewModel Workspace, FakeBackend Backend, FakeScriptFileService Scripts)> OpenAsync(FakeBackend backend)
    {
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

    private static MyDataAdministrator.Application.Contracts.Queries.QueryResultPageDto ResultPage() =>
        new([new("a", "INTEGER", false)], [[1L]], null, false);

    [Fact]
    public async Task QueryResult_ExportsTheExecutedText_ToTheChosenFileAndFormat()
    {
        var backend = new FakeBackend { Execute = (_, _) => Task.FromResult<Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(FakeBackend.Summary(ResultPage())) };
        var (workspace, _, scripts) = await OpenAsync(backend);
        workspace.Document.SetText("select a from t");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var export = workspace.Results[0].Export!;
        export.Bom = false;
        scripts.NextExportFile = new ExportFileChoice(Path.GetFullPath("out.jsonl"), ExportFormat.JsonLines);

        await export.ExportCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.ExportRequests);
        Assert.Equal("select a from t", request.Sql);
        Assert.Null(request.ObjectId);
        Assert.Equal(ExportFormat.JsonLines, request.Format);
        Assert.Equal(Path.GetFullPath("out.jsonl"), request.FilePath);
        Assert.False(request.Options.Bom);
        Assert.True(request.Options.ProtectFormulas);
        Assert.Contains("3", export.Status, StringComparison.Ordinal);
        Assert.False(export.StatusIsError);
    }

    [Fact]
    public async Task GivingUpTheDialog_ExportsNothing()
    {
        var backend = new FakeBackend { Execute = (_, _) => Task.FromResult<Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(FakeBackend.Summary(ResultPage())) };
        var (workspace, _, scripts) = await OpenAsync(backend);
        workspace.Document.SetText("select 1");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        scripts.NextExportFile = null;

        await workspace.Results[0].Export!.ExportCommand.ExecuteAsync(null);

        Assert.Empty(backend.ExportRequests);
        Assert.Null(workspace.Results[0].Export!.Status);
    }

    [Fact]
    public async Task AFailure_IsShown_AndTheCommandIsFreeAgain()
    {
        var backend = new FakeBackend
        {
            Execute = (_, _) => Task.FromResult<Result<MyDataAdministrator.Application.Contracts.Queries.QueryExecutionSummaryDto>>(FakeBackend.Summary(ResultPage())),
            Export = _ => Error.Validation("export.requires_single_read", "Only one read statement can be exported."),
        };
        var (workspace, _, scripts) = await OpenAsync(backend);
        workspace.Document.SetText("select 1; select 2");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var export = workspace.Results[0].Export!;
        scripts.NextExportFile = new ExportFileChoice(Path.GetFullPath("out.csv"), ExportFormat.Csv);

        await export.ExportCommand.ExecuteAsync(null);

        Assert.True(export.StatusIsError);
        Assert.Contains(MyDataAdministrator.Presentation.Resources.Messages.Translate("Only one read statement can be exported."), export.Status, StringComparison.Ordinal);
        Assert.True(export.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task OpenedTable_ExportsTheWholeTable_WithTheFilterAndSortOnScreen()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table)];
        backend.Browse = _ => Result<MyDataAdministrator.Application.Contracts.Browsing.DataPageDto>.Success(ConnectionManagementViewModelTests.Page(more: false, keyset: false));
        var (workspace, _, scripts) = await OpenAsync(backend);
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        workspace.SelectedNode = main.Children[0];
        await workspace.OpenDataCommand.ExecuteAsync(null);
        var browser = workspace.Results[0].Browser!;
        await browser.SortCommand.ExecuteAsync("name");
        scripts.NextExportFile = new ExportFileChoice(Path.GetFullPath("customers.sql"), ExportFormat.Insert);

        await workspace.Results[0].Export!.ExportCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.ExportRequests);
        Assert.Equal("table/main/customers", request.ObjectId);
        Assert.Null(request.Sql);
        Assert.Equal(ExportFormat.Insert, request.Format);
        Assert.Equal("name", Assert.Single(request.Sort).Column);
        Assert.NotNull(request.Columns);
    }
}
