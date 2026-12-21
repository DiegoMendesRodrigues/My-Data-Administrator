using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Compare;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Compare page: pick two structures, compare, show the groups and the proposed script (RF-MDA-042).</summary>
public sealed class CompareViewModelTests
{
    private static async Task<(CompareViewModel Page, FakeBackend Backend, FakeModelFileService Files)> BuildAsync(bool open = true)
    {
        var backend = new FakeBackend { Schema = new SchemaSnapshot("sqlite", "3", "shop.db", [], []) };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var files = new FakeModelFileService();
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        if (open)
        {
            await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        }

        return (new CompareViewModel(new FakeRunner(backend), workspaces, new FakeModelSerializer(), files), backend, files);
    }

    private static SchemaPlan Plan() => new(
        [
            new(SchemaDifferenceClass.Difference, "table.drop", "old", "will be dropped", true),
            new(SchemaDifferenceClass.Difference, "table.add", "new", "will be created", false),
            new(SchemaDifferenceClass.Incompatibility, "ddl.alter_column_unsupported", "t.c", "cannot alter", false),
            new(SchemaDifferenceClass.NotVerifiable, "check.not_verifiable", "t", "not compared", false),
        ],
        new SchemaScript([new("DROP TABLE old", "old", true), new("CREATE TABLE new", "new", false)], [new("ddl.alter_column_unsupported", "t.c", "cannot alter", true)]));

    [Fact]
    public async Task WithoutSources_CompareIsDisabled_AndThePageExplainsWhy()
    {
        var (page, _, _) = await BuildAsync(open: false);

        await page.OnNavigatedToAsync();

        Assert.False(page.CompareCommand.CanExecute(null));
        Assert.Equal(Strings.CompareNoSource, page.Status);
    }

    [Fact]
    public async Task OpenConnectionsAreSources_AndAModelFileCanBeTheOtherSide()
    {
        var (page, backend, files) = await BuildAsync();
        await page.OnNavigatedToAsync();
        files.Files["model.mdamodel.json"] = "postgresql|orders,items";
        files.NextOpenPath = "model.mdamodel.json";

        await page.OpenDesiredCommand.ExecuteAsync(null);
        page.Current = page.Sources[0];
        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal(2, page.Sources.Count);
        Assert.Equal("model.mdamodel.json", page.Desired!.Label);
        Assert.Equal(["orders", "items"], backend.LastCompare!.Value.Desired.Tables.Select(t => t.Name));
        Assert.Equal("sqlite", backend.LastCompare.Value.Current.Dialect);
    }

    [Fact]
    public async Task Compare_ShowsTheGroups_MarksTheDestructive_AndPreviewsTheScript()
    {
        var (page, backend, files) = await BuildAsync();
        backend.CompareResult = Plan();
        await page.OnNavigatedToAsync();
        files.Files["m.mdamodel.json"] = "sqlite|a";
        files.NextOpenPath = "m.mdamodel.json";
        await page.OpenDesiredCommand.ExecuteAsync(null);
        page.Current = page.Sources[0];

        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal(
            [$"{Strings.CompareDifferences} (2)", $"{Strings.CompareIncompatibilities} (1)", $"{Strings.CompareNotVerifiable} (1)"],
            page.Groups.Select(g => g.Title));
        Assert.StartsWith("⚠ " + Strings.CompareDestructive, page.Groups[0].Lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain(Strings.CompareDestructive, page.Groups[0].Lines[1], StringComparison.Ordinal);
        Assert.Contains("DROP TABLE old;", page.ScriptText, StringComparison.Ordinal);
        Assert.StartsWith("-- " + Strings.CompareDestructive, page.ScriptText, StringComparison.Ordinal);
        Assert.True(page.HasScriptNotes);
        Assert.True(page.StatusIsError);
        Assert.False(page.IsBusy);
    }

    [Fact]
    public async Task Compare_OfEquivalentStructures_SaysThereIsNothingToSynchronize()
    {
        var (page, _, _) = await BuildAsync();
        await page.OnNavigatedToAsync();
        page.Desired = page.Sources[0];
        page.Current = page.Sources[0];

        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal(Strings.CompareNoChanges, page.Status);
        Assert.Empty(page.Groups);
        Assert.False(page.HasScript);
    }

    [Fact]
    public async Task AFailureOfTheRead_IsShown_AndNothingIsCompared()
    {
        var (page, backend, _) = await BuildAsync();
        backend.SchemaError = Error.Conflict("schema.read_failed", "The read failed.");
        await page.OnNavigatedToAsync();
        page.Desired = page.Sources[0];
        page.Current = page.Sources[0];

        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal("The read failed.", page.Status);
        Assert.True(page.StatusIsError);
        Assert.Null(backend.LastCompare);
    }

    [Fact]
    public async Task AnInvalidModelFile_IsReported()
    {
        var (page, _, files) = await BuildAsync();
        files.Files["bad.mdamodel.json"] = "not a model";
        files.NextOpenPath = "bad.mdamodel.json";

        await page.OpenCurrentCommand.ExecuteAsync(null);

        Assert.True(page.StatusIsError);
        Assert.Null(page.Current);
    }
}
