using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Model;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Model page: read the structure of an open connection, save and open model files (RF-MDA-040).</summary>
public sealed class ModelViewModelTests
{
    private static SchemaSnapshot Snapshot() => new(
        "sqlite",
        "3.46",
        "shop.db",
        [
            new("main", "orders", [new("id", "INTEGER", null, null, null, null, false, null, true), new("note", "TEXT", null, null, null, null, true, "'x'", false)],
                new SchemaKey(null, ["id"]), [new SchemaKey(null, ["note"])],
                [new SchemaForeignKey(null, ["id"], "main", "customers", ["id"], "CASCADE", "NO ACTION")],
                [new SchemaIndex("ix", ["note"], false)], [new SchemaCheck("ck", "(id > 0)")]),
        ],
        [new SchemaWarning("schema.checks_not_read", "Check constraints of SQLite are not read.", "main.orders")]);

    private static async Task<(ModelViewModel Page, FakeBackend Backend, FakeModelFileService Files, SessionWorkspaceViewModel Workspace)> BuildAsync(bool open = true)
    {
        var backend = new FakeBackend { Schema = Snapshot() };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var files = new FakeModelFileService();
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        if (open)
        {
            await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        }

        var page = new ModelViewModel(new FakeRunner(backend), workspaces, new FakeModelSerializer(), files, new FakeDiagrams(), new FakeImages(), new FakeDictionary());
        return (page, backend, files, workspaces.Workspaces.FirstOrDefault()!);
    }

    [Fact]
    public async Task TheTreeAndTheDiagramSelectTheSameTable()
    {
        var (page, _, _, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);
        Assert.True(page.HasDiagram);
        var table = Assert.Single(page.Tables);

        page.SelectedNode = table;
        Assert.Equal("main.orders", page.SelectedTableId);

        page.SelectedNode = null;
        page.SelectedTableId = null;
        page.SelectedTableId = "main.orders";
        Assert.Same(table, page.SelectedNode);
    }

    [Fact]
    public async Task TheDiagramExports_AsPng_Svg_AndPdf()
    {
        var (page, _, files, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);

        files.NextDiagramPath = "d.png";
        await page.ExportPngCommand.ExecuteAsync(null);
        files.NextDiagramPath = "d.pdf";
        await page.ExportPdfCommand.ExecuteAsync(null);
        files.NextDiagramPath = "d.svg";
        await page.ExportSvgCommand.ExecuteAsync(null);

        Assert.Equal([0x89, 0x50, 0x4E, 0x47], files.Binary["d.png"]);
        Assert.Equal([37, 80, 68, 70], files.Binary["d.pdf"]);
        Assert.Equal("<svg/>", System.Text.Encoding.UTF8.GetString(files.Binary["d.svg"]));
        Assert.Equal(Strings.Format(Strings.ModelDiagramSaved, "d.svg"), page.Status);
    }

    [Fact]
    public async Task WithoutADiagram_TheExportIsDisabled()
    {
        var (page, _, _, _) = await BuildAsync();

        Assert.False(page.ExportPngCommand.CanExecute(null));
    }

    [Fact]
    public async Task AfterTheRead_TheExportButtonsAreEnabled()
    {
        var (page, _, _, _) = await BuildAsync();
        await page.OnNavigatedToAsync();

        await page.ReadCommand.ExecuteAsync(null);

        Assert.True(page.ExportPngCommand.CanExecute(null));
        Assert.True(page.ExportSvgCommand.CanExecute(null));
        Assert.True(page.ExportPdfCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithoutAnOpenConnection_ReadIsDisabled_AndThePageExplainsWhy()
    {
        var (page, _, _, _) = await BuildAsync(open: false);

        await page.OnNavigatedToAsync();

        Assert.False(page.ReadCommand.CanExecute(null));
        Assert.True(page.IsEmpty);
        Assert.False(page.StatusIsError);
        Assert.Equal(Strings.ModelNoConnection, page.Status);
    }

    [Fact]
    public async Task Read_ShowsTheStructureAsATree_WithWarnings()
    {
        var (page, backend, _, workspace) = await BuildAsync();
        await page.OnNavigatedToAsync();
        page.SelectedSchema = new("main", "main");

        await page.ReadCommand.ExecuteAsync(null);

        Assert.Equal((workspace.Session.SessionId.Value, "main"), backend.LastSchemaRead);
        Assert.True(page.HasModel);
        var table = Assert.Single(page.Tables);
        Assert.Equal("main.orders", table.Name);
        Assert.Equal(
            ["id", "note", Strings.ModelPrimaryKey, Strings.ModelUniqueKey, Strings.ModelForeignKey, Strings.ModelIndex, Strings.ModelCheck],
            table.Children.Select(c => c.Name));
        Assert.Contains(Strings.ModelNotNull, table.Children[0].Detail, StringComparison.Ordinal);
        Assert.Contains(Strings.Format(Strings.ModelDefault, "'x'"), table.Children[1].Detail, StringComparison.Ordinal);
        Assert.Contains("main.customers(id)", table.Children[4].Detail, StringComparison.Ordinal);
        Assert.Contains("ON DELETE CASCADE", table.Children[4].Detail, StringComparison.Ordinal);
        Assert.Single(page.Warnings);
        Assert.True(page.HasWarnings);
        Assert.Contains("sqlite", page.Summary, StringComparison.Ordinal);
        Assert.False(page.IsBusy);
        Assert.False(page.StatusIsError);
    }

    [Fact]
    public async Task AFailedRead_ShowsTheError_AndKeepsWhatWasShown()
    {
        var (page, backend, _, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);
        backend.SchemaError = Error.Unsupported("schema.unsupported", "This connector does not read the structure of the database.");

        await page.ReadCommand.ExecuteAsync(null);

        Assert.True(page.StatusIsError);
        Assert.Equal("This connector does not read the structure of the database.", page.Status);
        Assert.True(page.HasModel);
        Assert.False(page.IsBusy);
    }

    [Fact]
    public async Task Save_WritesTheModelFile_AndACancelledDialogWritesNothing()
    {
        var (page, _, files, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);

        await page.SaveCommand.ExecuteAsync(null);
        Assert.Empty(files.Files);

        files.NextSavePath = "C:/models/shop.mdamodel.json";
        await page.SaveCommand.ExecuteAsync(null);

        Assert.Equal("sqlite|orders", files.Files["C:/models/shop.mdamodel.json"]);
        Assert.Contains("shop.mdamodel.json", page.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateScript_ShowsThePreviewAndTheNotes_ForTheChosenDialect()
    {
        var (page, backend, _, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        Assert.Equal(["sqlite", "pg"], page.ScriptTargets.Select(t => t.Value));
        Assert.False(page.GenerateScriptCommand.CanExecute(null));
        await page.ReadCommand.ExecuteAsync(null);
        Assert.Null(page.SelectedScriptTarget);
        Assert.False(page.GenerateScriptCommand.CanExecute(null));
        backend.ScriptResult = new SchemaScript(
            [new("CREATE TABLE a (x int)", "a", false), new("CREATE INDEX i ON a (x)", "a", false)],
            [new("ddl.type_no_equivalent", "a.y", "no type", true), new("ddl.identity_unsupported", "a.z", "no identity", false)]);
        page.SelectedScriptTarget = page.ScriptTargets[1];
        Assert.True(page.GenerateScriptCommand.CanExecute(null));

        await page.GenerateScriptCommand.ExecuteAsync(null);

        Assert.Equal("pg", backend.LastScript!.Value.Target);
        Assert.Equal("CREATE TABLE a (x int);\n\nCREATE INDEX i ON a (x);", page.ScriptText);
        Assert.True(page.HasScript);
        Assert.Equal(
            [$"{Strings.ModelScriptIncompatible}: a.y: no type", $"{Strings.ModelScriptWarning}: a.z: no identity"],
            page.ScriptNotes);
        Assert.True(page.StatusIsError);
        Assert.Equal(Strings.Format(Strings.ModelScriptBlocked, 2, 1), page.Status);
    }

    [Fact]
    public async Task ANewModel_ClearsThePreviousScript()
    {
        var (page, _, files, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);
        page.SelectedScriptTarget = page.ScriptTargets[0];
        await page.GenerateScriptCommand.ExecuteAsync(null);
        Assert.True(page.HasScript);
        Assert.False(page.StatusIsError);

        files.Files["a.mdamodel.json"] = "sqlite|t";
        files.NextOpenPath = "a.mdamodel.json";
        await page.OpenCommand.ExecuteAsync(null);

        Assert.False(page.HasScript);
        Assert.Empty(page.ScriptNotes);
    }

    [Fact]
    public async Task Save_IsDisabledUntilAModelIsShown()
    {
        var (page, _, _, _) = await BuildAsync();

        Assert.False(page.SaveCommand.CanExecute(null));
        await page.OnNavigatedToAsync();
        await page.ReadCommand.ExecuteAsync(null);
        Assert.True(page.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Open_ShowsTheModelOfAFile_AndRejectsAnInvalidOne()
    {
        var (page, _, files, _) = await BuildAsync(open: false);
        files.Files["a.mdamodel.json"] = "postgresql|customers,orders";
        files.Files["bad.mdamodel.json"] = "garbage";

        files.NextOpenPath = "a.mdamodel.json";
        await page.OpenCommand.ExecuteAsync(null);
        Assert.Equal(["customers", "orders"], page.Tables.Select(t => t.Name));
        Assert.False(page.StatusIsError);

        files.NextOpenPath = "bad.mdamodel.json";
        await page.OpenCommand.ExecuteAsync(null);
        Assert.True(page.StatusIsError);
        Assert.Equal(2, page.Tables.Count);

        files.NextOpenPath = null;
        await page.OpenCommand.ExecuteAsync(null);
        Assert.Equal(2, page.Tables.Count);
    }
}

internal sealed class FakeDictionary : MyDataAdministrator.Application.Abstractions.Schema.IDataDictionaryService
{
    public string ToMarkdown(MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot snapshot, MyDataAdministrator.Application.Abstractions.Schema.DictionaryLabels labels) => "md";

    public string ToHtml(MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot snapshot, MyDataAdministrator.Application.Abstractions.Schema.DictionaryLabels labels) => "html";
}
