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
        Assert.StartsWith("⚠ " + Strings.CompareDestructive, page.Groups[0].Lines[0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Strings.CompareDestructive, page.Groups[0].Lines[1].Text, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE old;", page.ScriptText, StringComparison.Ordinal);
        Assert.StartsWith("-- " + Strings.CompareDestructive, page.ScriptText, StringComparison.Ordinal);
        Assert.True(page.HasScriptNotes);
        Assert.True(page.StatusIsError);
        Assert.False(page.IsBusy);
    }

    [Theory]
    [InlineData("txt")]
    [InlineData("md")]
    [InlineData("docx")]
    public async Task Export_WritesTheResultWithItsSeverities(string format)
    {
        var (page, backend, files) = await BuildAsync();
        backend.CompareResult = Plan();
        await page.OnNavigatedToAsync();
        page.Desired = page.Sources[0];
        page.Current = page.Sources[0];
        await page.CompareCommand.ExecuteAsync(null);
        files.NextDiagramPath = "report." + format;

        await page.ExportCommand.ExecuteAsync(format);

        string content;
        if (format == "docx")
        {
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(files.Binary["report.docx"]));
            using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
            content = System.Xml.Linq.XDocument.Parse(await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Root!.Value;
        }
        else
        {
            content = files.Files["report." + format];
        }

        Assert.Contains(Strings.CompareSeveritySevere, content, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE old;", content, StringComparison.Ordinal);
        Assert.Equal(Strings.Format(Strings.CompareExported, "report." + format), page.Status);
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

    private static SchemaPlan Runnable() => new(
        [new(SchemaDifferenceClass.Difference, "table.drop", "old", "will be dropped", true)],
        new SchemaScript([new("DROP TABLE old", "old", true)], []));

    private static async Task<(CompareViewModel Page, FakeBackend Backend)> ComparedAsync()
    {
        var (page, backend, files) = await BuildAsync();
        backend.CompareResult = Runnable();
        await page.OnNavigatedToAsync();
        files.Files["m.mdamodel.json"] = "sqlite|a";
        files.NextOpenPath = "m.mdamodel.json";
        await page.OpenDesiredCommand.ExecuteAsync(null);
        page.Current = page.Sources[0];
        await page.CompareCommand.ExecuteAsync(null);
        return (page, backend);
    }

    [Fact]
    public async Task Apply_AsksForConfirmationFirst_AndRunsOnlyWhenConfirmed_WithTheTokenOfThePreview()
    {
        var (page, backend) = await ComparedAsync();
        Assert.True(page.ApplyCommand.CanExecute(null));

        await page.ApplyCommand.ExecuteAsync(null);

        Assert.True(page.HasPendingConfirmation);
        Assert.Contains("1", page.PendingText, StringComparison.Ordinal);
        Assert.Null(backend.LastSync);
        Assert.False(page.ApplyCommand.CanExecute(null));

        backend.MigrationRuns.Add(new(Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, MyDataAdministrator.Domain.Migration.MigrationStatus.Applied, 1, 1, true, null));
        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal("tok", backend.LastSync!.ConfirmationToken);
        Assert.Equal(Strings.Format(Strings.CompareApplied, 1), page.Status);
        Assert.False(page.StatusIsError);
        Assert.False(page.HasPendingConfirmation);
        Assert.Single(page.History);
        Assert.Contains(Strings.MigrationApplied, page.History[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_CanBeCancelled_AndNothingRuns()
    {
        var (page, backend) = await ComparedAsync();
        await page.ApplyCommand.ExecuteAsync(null);

        page.CancelApplyCommand.Execute(null);

        Assert.False(page.HasPendingConfirmation);
        Assert.Null(backend.LastSync);
        Assert.Equal(Strings.CompareCancelled, page.Status);
        Assert.True(page.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_IsOffForAFile_AndForAScriptTheDialectCannotRun()
    {
        var (page, _, files) = await BuildAsync();
        await page.OnNavigatedToAsync();
        files.Files["m.mdamodel.json"] = "sqlite|a";
        files.NextOpenPath = "m.mdamodel.json";
        await page.OpenDesiredCommand.ExecuteAsync(null);
        await page.OpenCurrentCommand.ExecuteAsync(null);
        await page.CompareCommand.ExecuteAsync(null);
        Assert.False(page.ApplyCommand.CanExecute(null));

        var (blocked, backend) = await ComparedAsync();
        backend.CompareResult = new SchemaPlan([], new SchemaScript([new("X", "t", false)], [new("ddl.alter_column_unsupported", "t.c", "cannot", true)]));
        await blocked.CompareCommand.ExecuteAsync(null);
        Assert.False(blocked.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_OnAReadOnlyConnection_SaysItIsBlocked()
    {
        var (page, backend) = await ComparedAsync();
        backend.PreviewResult = new SyncPreviewDto(Runnable(), true, false, true, "sync.read_only", null);

        await page.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(Strings.CompareReadOnly, page.Status);
        Assert.True(page.StatusIsError);
        Assert.False(page.HasPendingConfirmation);
    }

    [Fact]
    public async Task APartialRun_IsShownAsAWarning_WithWhatStays()
    {
        var (page, backend) = await ComparedAsync();
        backend.SyncResult = new SyncResultDto(SyncStatus.PartiallyApplied, 3, 1, "db.object_exists", "exists", 2, null);
        await page.ApplyCommand.ExecuteAsync(null);

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Format(Strings.ComparePartial, 1, 3, 2, "exists"), page.Status);
        Assert.True(page.StatusIsError);
    }
}
