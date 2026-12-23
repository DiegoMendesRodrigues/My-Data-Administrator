using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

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

    // Two open connections, compared, with the synchronization waiting for its confirmation.
    private static async Task<(CompareViewModel Page, FakeBackend Backend)> PairAsync(bool replace = false)
    {
        var backend = new FakeBackend { Schema = new SchemaSnapshot("sqlite", "3", "shop.db", [], []), CompareResult = Runnable() };
        backend.Connections.Add(ShellAndPagesTests.Dto("Origem"));
        backend.Connections.Add(ShellAndPagesTests.Dto("Destino"));
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        await connections.Connections[1].OpenCommand.ExecuteAsync(null);
        var page = new CompareViewModel(new FakeRunner(backend), workspaces, new FakeModelSerializer(), new FakeModelFileService());
        await page.OnNavigatedToAsync();
        page.Desired = page.Sources[0];
        page.Current = page.Sources[1];
        page.ReplaceTarget = replace;
        await page.CompareCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);
        return (page, backend);
    }

    private static string Applied => Strings.Format(Strings.CompareApplied, 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Apply_ThenCopiesTheRowsOfTheDesiredConnection_AndEndsWithSuccess(bool replace)
    {
        var (page, backend) = await PairAsync(replace);

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal([null, "copy-token"], backend.CopyRequests.Select(r => r.ConfirmationToken));
        Assert.All(backend.CopyRequests, r =>
        {
            Assert.Equal(page.Desired!.Workspace!.Session.SessionId.Value, r.SourceSessionId);
            Assert.Equal(page.Current!.Workspace!.Session.SessionId.Value, r.TargetSessionId);
            Assert.Equal(replace, r.ReplaceTarget);
        });
        Assert.Equal($"{Applied} {Strings.Format(Strings.CompareCopyDone, 13, 1)}", page.Status);
        Assert.False(page.StatusIsError);
        Assert.False(page.IsBusy);
        Assert.Equal((13L, Strings.CompareSummaryCopied), (page.Summary[0].RowsCopied, page.Summary[0].State));
    }

    // Runs an action and returns the messages announced meanwhile; other tests may announce theirs at the same time.
    private static async Task<(bool IsError, string Text)[]> NoticesAsync(Func<Task> action)
    {
        var posted = new System.Collections.Concurrent.ConcurrentQueue<(bool, string)>();
        void OnPosted(object? sender, UserNotice notice) => posted.Enqueue((notice.IsError, notice.Text));
        UserNotices.Posted += OnPosted;
        try
        {
            await action();
        }
        finally
        {
            UserNotices.Posted -= OnPosted;
        }

        return [.. posted];
    }

    [Fact]
    public async Task ACopyAfterApply_IsAnnouncedOnce_WithTheFinalResult()
    {
        var (page, _) = await PairAsync();

        var notices = await NoticesAsync(() => page.ConfirmApplyCommand.ExecuteAsync(null));

        Assert.Single(notices, n => n == (false, page.Status!));
        Assert.DoesNotContain(notices, n => n.Text == Strings.CompareCopyAnalysing || n.Text == Applied);
    }

    [Fact]
    public async Task ACopyThatFailsAfterApply_EndsWithTheTableAndTheReason()
    {
        var (page, backend) = await PairAsync();
        backend.CopyTables = [new("admin", 1, 0, 0, false), new("records", 13, 0, 0, false)];
        backend.CopyOutcome = () => new CopyDatabaseReportDto(false, 2, 14, 0, 0, "postgresql.22001", "value too long", "records", null) { Details = backend.CopyTables };

        var notices = await NoticesAsync(() => page.ConfirmApplyCommand.ExecuteAsync(null));

        Assert.Equal($"{Applied} {Strings.Format(Strings.CompareCopyFailed, "records", "value too long")}", page.Status);
        Assert.True(page.StatusIsError);
        Assert.Single(notices, n => n == (true, page.Status!));
        Assert.Equal([Strings.CompareSummaryNotCopied, Strings.CompareSummaryFailed], page.Summary.Select(r => r.State));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostConnectionInTheAnalysisOrInTheCopy_EndsAsAFailureWithTheReason(bool inTheAnalysis)
    {
        var (page, backend) = await PairAsync();
        Result<CopyDatabaseReportDto> Lost() => new Error("postgresql.unreachable", "The server is gone.", ErrorCategory.Network);
        if (inTheAnalysis)
        {
            backend.CopyAnalysis = Lost;
        }
        else
        {
            backend.CopyOutcome = Lost;
        }

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal($"{Applied} {Strings.Format(Strings.CompareCopyNotDone, "The server is gone.")}", page.Status);
        Assert.True(page.StatusIsError);
        Assert.All(page.Summary, r => Assert.Equal(Strings.CompareSummaryNotCopied, r.State));
    }

    [Fact]
    public async Task ACopyThatStoppedByItself_SaysSo()
    {
        var (page, backend) = await PairAsync();
        backend.CopyAnalysis = Result<CopyDatabaseReportDto>.Cancelled;

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal($"{Applied} {Strings.Format(Strings.CompareCopyAnalysisTimeout, 3)}", page.Status);
        Assert.True(page.StatusIsError);
    }

    [Fact]
    public async Task ReplacingRowsAfterApply_ListsTheDeletionsFirst_AndCopiesOnlyWhenConfirmed()
    {
        var (page, backend) = await PairAsync(replace: true);
        backend.CopyTables = [new("admin", 1, 0, 0, false), new("records", 13, 4, 0, false)];

        var notices = await NoticesAsync(() => page.ConfirmApplyCommand.ExecuteAsync(null));

        Assert.True(page.HasPendingCopy);
        Assert.Contains("records (4)", page.PendingCopyText, StringComparison.Ordinal);
        Assert.DoesNotContain("admin (", page.PendingCopyText, StringComparison.Ordinal);
        Assert.Single(backend.CopyRequests);
        Assert.DoesNotContain(notices, n => n.Text == page.Status);

        await page.ConfirmCopyCommand.ExecuteAsync(null);

        Assert.Equal((2, "copy-token", true), (backend.CopyRequests.Count, backend.CopyRequests[1].ConfirmationToken, backend.CopyRequests[1].ReplaceTarget));
        Assert.Equal(Strings.Format(Strings.CompareCopyDone, 14, 2), page.Status);
        Assert.Equal([Strings.CompareSummaryCopied, Strings.CompareSummaryReplaced], page.Summary.Select(r => r.State));
    }

    [Fact]
    public async Task RefusingTheDeletions_CopiesNothing_AndTheSummarySaysSo()
    {
        var (page, backend) = await PairAsync(replace: true);
        backend.CopyTables = [new("records", 13, 4, 0, false)];
        await page.ConfirmApplyCommand.ExecuteAsync(null);

        page.CancelCopyCommand.Execute(null);

        Assert.Single(backend.CopyRequests);
        Assert.Equal(Strings.CompareCopyCancelled, page.Status);
        Assert.Equal(Strings.CompareSummaryNotCopied, Assert.Single(page.Summary).State);
    }

    [Fact]
    public async Task TargetsThatAlreadyHaveRows_AreReportedAsNotCopied()
    {
        var (page, backend) = await PairAsync();
        backend.CopyAnalysis = () => new CopyDatabaseReportDto(false, 0, 0, 0, 0, "copy.target_not_empty", "rows", null, null)
        {
            Details = [new("records", 13, 4, 0, true)],
        };

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal($"{Applied} {Strings.CompareCopyAllHaveRows}", page.Status);
        Assert.True(page.StatusIsError);
    }

    [Fact]
    public async Task EqualStructures_PointToTheCopyOfTheData()
    {
        var (page, backend) = await PairAsync();
        backend.CompareResult = new SchemaPlan([], new SchemaScript([], []));

        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal($"{Strings.CompareNoChanges} {Strings.CompareCopyHint}", page.Status);
        Assert.True(page.CopyDataCommand.CanExecute(null));
    }

    // As PairAsync, but with the page of the shell, which hears about the sessions that close.
    private static async Task<(CompareViewModel Page, FakeBackend Backend, WorkspaceHost Workspaces, ConnectionsViewModel Connections)> ShellPairAsync()
    {
        var backend = new FakeBackend { Schema = new SchemaSnapshot("sqlite", "3", "shop.db", [], []), CompareResult = Runnable() };
        backend.Connections.Add(ShellAndPagesTests.Dto("Origem"));
        backend.Connections.Add(ShellAndPagesTests.Dto("Destino"));
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        await connections.Connections[1].OpenCommand.ExecuteAsync(null);
        var page = shell.Pages.OfType<CompareViewModel>().Single();
        await page.OnNavigatedToAsync();
        page.Desired = page.Sources[0];
        page.Current = page.Sources[1];
        return (page, backend, workspaces, connections);
    }

    private static Guid IdOf(CompareSource side) => side.Workspace!.Session.SessionId.Value;

    private static Task CloseAsync(CompareSource side) => side.Workspace!.CloseCommand.ExecuteAsync(null);

    [Fact]
    public async Task AClosedSession_KeepsTheConnectionPicked_AndIsOpenedAgainToCompare()
    {
        var (page, backend, workspaces, _) = await ShellPairAsync();
        var (desired, current) = (page.Desired, page.Current!);
        var before = IdOf(current);

        await CloseAsync(current);

        Assert.Same(current, page.Current);
        Assert.Null(current.Workspace);
        Assert.True(page.CompareCommand.CanExecute(null));

        await page.CompareCommand.ExecuteAsync(null);

        Assert.Equal((desired, current), (page.Desired, page.Current));
        Assert.NotEqual(before, IdOf(current));
        Assert.Equal(IdOf(current), backend.LastSchemaRead!.Value.Session);
        Assert.False(page.StatusIsError, page.Status);
        Assert.Equal(2, workspaces.Workspaces.Count);
        Assert.Equal(2, page.Sources.Count);
        await page.OnNavigatedToAsync();
        Assert.Equal(2, page.Sources.Count);
    }

    [Fact]
    public async Task ASessionThatCannotBeOpenedAgain_IsReportedWithItsReason()
    {
        var (page, backend, _, _) = await ShellPairAsync();
        await CloseAsync(page.Current!);
        backend.OpenError = Error.Conflict("x.offline", "offline");

        await page.CompareCommand.ExecuteAsync(null);

        Assert.True(page.StatusIsError);
        Assert.Contains("offline", page.Status, StringComparison.Ordinal);
        Assert.Null(backend.LastCompare);
    }

    [Fact]
    public async Task AConfirmedCopy_WhoseSessionWasClosed_IsAnalysedAgain_AndGoesOnWithTheSameRows()
    {
        var (page, backend, _, _) = await ShellPairAsync();
        backend.CopyTables = [new("records", 13, 4, 0, false)];
        await page.CopyDataCommand.ExecuteAsync(null);
        Assert.True(page.HasPendingCopy);
        await CloseAsync(page.Current!);

        await page.ConfirmCopyCommand.ExecuteAsync(null);

        Assert.Equal([null, null, "copy-token"], backend.CopyRequests.Select(r => r.ConfirmationToken));
        Assert.Equal(IdOf(page.Current!), backend.CopyRequests[2].TargetSessionId);
        Assert.NotEqual(backend.CopyRequests[0].TargetSessionId, backend.CopyRequests[2].TargetSessionId);
        Assert.Equal(Strings.Format(Strings.CompareCopyDone, 13, 1), page.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConfirmedCopy_WhoseSessionWasClosed_AsksAgain_WhenTheRowsOrTheDatabaseChanged(bool rows)
    {
        var (page, backend, _, connections) = await ShellPairAsync();
        backend.CopyTables = [new("records", 13, 4, 0, false)];
        await page.CopyDataCommand.ExecuteAsync(null);
        await CloseAsync(page.Current!);
        if (rows)
        {
            backend.CopyTables = [new("records", 13, 900, 0, false)];
        }
        else
        {
            var i = backend.Connections.FindIndex(c => c.Name == "Destino");
            backend.Connections[i] = backend.Connections[i] with { Endpoint = "C:/other.db" };
            await connections.RefreshCommand.ExecuteAsync(null);
        }

        await page.ConfirmCopyCommand.ExecuteAsync(null);

        Assert.All(backend.CopyRequests, r => Assert.Null(r.ConfirmationToken));
        Assert.True(page.HasPendingCopy);
        Assert.Contains(rows ? "records (900)" : "records (4)", page.PendingCopyText, StringComparison.Ordinal);
        Assert.Equal(Strings.CompareReopenAsk, page.Status);

        // The new answer is good for what is on screen now.
        await page.ConfirmCopyCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format(Strings.CompareCopyDone, 13, 1), page.Status);
    }

    [Fact]
    public async Task ASessionClosedDuringTheCopy_IsOpenedAgain_AndTheCopyStartsOver()
    {
        var (page, backend, _, _) = await ShellPairAsync();
        var closed = false;
        async Task<Result<CopyDatabaseReportDto>> CloseMeanwhileAsync()
        {
            closed = true;
            await CloseAsync(page.Current!);
            return Result<CopyDatabaseReportDto>.Cancelled();
        }

        backend.OnCopy = () => closed ? null : CloseMeanwhileAsync();
        await page.CompareCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.Equal([null, "copy-token", null, "copy-token"], backend.CopyRequests.Select(r => r.ConfirmationToken));
        Assert.Equal($"{Applied} {Strings.Format(Strings.CompareCopyDone, 13, 1)}", page.Status);
        Assert.False(page.StatusIsError);
    }

    [Fact]
    public async Task ACopyWhoseCommitIsUnknown_IsNeverRepeated_AndSaysSo()
    {
        var (page, backend) = await PairAsync();
        backend.CopyOutcome = () => new CopyDatabaseReportDto(false, 1, 13, 0, 0, "copy.commit_unknown", "dropped", null, null) { Details = backend.CopyTables };

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal(2, backend.CopyRequests.Count);
        Assert.Equal($"{Applied} {Strings.CompareCopyUnknown}", page.Status);
        Assert.Equal(Strings.CompareSummaryUnknown, Assert.Single(page.Summary).State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConfirmedSynchronization_WhoseSessionWasClosed_RunsOnlyTheSameScript(bool same)
    {
        var (page, backend, _, _) = await ShellPairAsync();
        await page.CompareCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);
        await CloseAsync(page.Current!);
        if (!same)
        {
            backend.PreviewResult = backend.PreviewResult.Value with { Plan = new SchemaPlan([], new SchemaScript([new("DROP TABLE other", "other", true)], [])) };
        }

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal(same ? 1 : 0, backend.Syncs);
        Assert.Equal(!same, page.StatusIsError);
        if (same)
        {
            Assert.Equal(IdOf(page.Current!), backend.LastSync!.SessionId);
        }
        else
        {
            Assert.Equal(Strings.CompareChanged, page.Status);
        }
    }

    [Fact]
    public async Task ASessionClosedWhileTheScriptRuns_NeverSendsTheScriptAgain()
    {
        var (page, backend, _, _) = await ShellPairAsync();
        await page.CompareCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);
        backend.OnSync = async () =>
        {
            await CloseAsync(page.Current!);
            return Result<SyncResultDto>.Cancelled();
        };

        await page.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal(1, backend.Syncs);
        Assert.Empty(backend.CopyRequests);
    }

    // The question appears while the page is busy; a button only looks at the command again when it is told to.
    [Fact]
    public async Task TheButtonsOfTheCopy_AreEnabledWhenTheAnalysisEnds()
    {
        var (page, backend) = await PairAsync(replace: true);
        page.CancelApplyCommand.Execute(null);
        backend.CopyTables = [new("records", 13, 4, 0, false)];
        var (confirm, cancel) = (false, false);
        page.ConfirmCopyCommand.CanExecuteChanged += (_, _) => confirm = page.ConfirmCopyCommand.CanExecute(null);
        page.CancelCopyCommand.CanExecuteChanged += (_, _) => cancel = page.CancelCopyCommand.CanExecute(null);

        await page.CopyDataCommand.ExecuteAsync(null);

        Assert.True(confirm);
        Assert.True(cancel);
    }
}
