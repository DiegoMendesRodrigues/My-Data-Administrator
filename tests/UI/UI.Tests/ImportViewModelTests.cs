using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Import of a file into the open table: preview, mapping, analysis and confirmation (RF-MDA-032, ADR-MDA-019).</summary>
public sealed class ImportViewModelTests
{
    private static async Task<(FakeBackend Backend, SessionWorkspaceViewModel Workspace, TableBrowserViewModel Browser, FakeScriptFileService Files)> OpenTableAsync()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table)];
        backend.Browse = _ =>
        {
            var columns = new MyDataAdministrator.Application.Contracts.Browsing.BrowseColumnDto[]
            {
                new("id", "INTEGER", true, BrowseValueKind.Integer),
                new("name", "TEXT", false, BrowseValueKind.Text),
            };
            var page = new MyDataAdministrator.Application.Contracts.Queries.QueryResultPageDto(
                [new("id", "INTEGER", false), new("name", "TEXT", true)], [[1L, "Ana"]], null, false);
            return new MyDataAdministrator.Application.Contracts.Browsing.DataPageDto(columns, page, null, true, true);
        };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var files = new FakeScriptFileService();
        var (shell, connections, _) = ShellAndPagesTests.Build(backend, scripts: files);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        workspace.SelectedNode = main.Children[0];
        await workspace.OpenDataCommand.ExecuteAsync(null);
        return (backend, workspace, workspace.Results[0].Browser!, files);
    }

    [Fact]
    public async Task Import_PreviewsMapsAnalysesConfirmsAndReloadsTheGrid()
    {
        var (backend, workspace, browser, files) = await OpenTableAsync();
        files.NextImportFile = Path.Combine(Path.GetTempPath(), "people.csv");
        backend.ImportPreview = _ => new MyDataAdministrator.Application.Contracts.Import.ImportPreviewDto(
            ["ID", "Name"], [["1", "Ana"]],
            [new("id", "INTEGER", true, true), new("name", "TEXT", false, true), new("photo", "BLOB", false, false)],
            [new(0, "id"), new(1, "name")], []);
        var analysis = new MyDataAdministrator.Application.Contracts.Import.ImportAnalysisDto("main.t", false, 2, 2, 0, false, true, ["photo"], []);
        var asked = new MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto("tok", "main.t", "Write", false, false, DateTimeOffset.UtcNow.AddMinutes(2));
        backend.ImportData = request => request.ConfirmationToken is null
            ? new MyDataAdministrator.Application.Contracts.Import.ImportReportDto(false, 2, 0, 0, true, "query.confirmation_required", "x", null, 1, analysis, asked)
            : new MyDataAdministrator.Application.Contracts.Import.ImportReportDto(true, 2, 2, 0, true, null, null, null, 1, analysis, null);
        var imports = browser.Import;
        Assert.True(browser.CanImport);

        await imports.ChooseCommand.ExecuteAsync(null);

        Assert.True(imports.IsOpen);
        Assert.Equal(3, imports.Mapping.Count);
        Assert.Equal(["0", "1", string.Empty], imports.Mapping.Select(m => m.Selected.Value));
        Assert.False(imports.Mapping[2].Mappable);

        var loads = backend.BrowseRequests.Count;
        await imports.AnalyzeCommand.ExecuteAsync(null);
        Assert.NotNull(imports.Confirmation);
        Assert.Contains("2", imports.Summary, StringComparison.Ordinal);
        Assert.Equal([new MyDataAdministrator.Application.Contracts.Import.ImportColumnMapping(0, "id"), new(1, "name")], backend.ImportRequests[0].Mapping);

        await imports.ConfirmImportCommand.ExecuteAsync(null);

        Assert.Equal("tok", backend.ImportRequests[^1].ConfirmationToken);
        Assert.Null(imports.Confirmation);
        Assert.False(imports.StatusIsError);
        Assert.True(backend.BrowseRequests.Count > loads);
    }

    [Fact]
    public async Task Import_AFailureIsShown_AndAnUnknownExtensionIsRefused()
    {
        var (backend, workspace, browser, files) = await OpenTableAsync();
        files.NextImportFile = Path.Combine(Path.GetTempPath(), "data.pdf");

        await browser.Import.ChooseCommand.ExecuteAsync(null);
        Assert.True(browser.Import.StatusIsError);
        Assert.Empty(browser.Import.Mapping);

        files.NextImportFile = Path.Combine(Path.GetTempPath(), "data.csv");
        backend.ImportPreview = _ => Error.Validation("import.file_unreadable", "Cannot read.");
        await browser.Import.ChooseCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format(Strings.ImportFailed, "Cannot read."), browser.Import.Status);
    }
}
