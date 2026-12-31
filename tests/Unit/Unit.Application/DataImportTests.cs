using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Application.DataImport;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Engines.ImportExport;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Importing a file into a table: analysis first, one transaction, no values in reports (RF-MDA-032, RN-MDA-009, ADR-MDA-019).</summary>
public sealed class DataImportTests : IDisposable
{
    private static readonly CapabilityDescriptor Import = new(CapabilityKeys.DataImport, CapabilityState.Complete);
    private static readonly CapabilityDescriptor Transactions = new(CapabilityKeys.Transactions, CapabilityState.Complete);

    private static readonly IImportReaderFactory Readers =
        new ServiceCollection().AddMdaImportExport().BuildServiceProvider().GetRequiredService<IImportReaderFactory>();

    private static readonly IExportWriterFactory Writers =
        new ServiceCollection().AddMdaImportExport().BuildServiceProvider().GetRequiredService<IExportWriterFactory>();

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mda-import-" + Guid.NewGuid().ToString("N"));

    public DataImportTests()
    {
        Directory.CreateDirectory(_dir);
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Objects =
        [
            Column("id", "INTEGER", key: true), Column("name", "VARCHAR(20)"), Column("price", "DECIMAL(10,2)"), Column("photo", "BLOB"),
        ];
        _connector.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_dir, true);

    private ImportDataUseCase UseCase() => new(
        _sessions, Readers, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits());

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private (Guid Id, FakeSession Session) Open(EnvironmentKind environment = EnvironmentKind.Test, bool readOnly = false, bool transactions = true)
    {
        _sessions.Environment = environment;
        var handle = _sessions.Add(_connector, readOnly, transactions ? [Import, Transactions] : [Import]);
        return (handle.Session.Descriptor.SessionId.Value, (FakeSession)handle.Session);
    }

    private string File(string content, string name = "data.csv")
    {
        var path = Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private static ImportRequest Request(Guid session, string path, ImportErrorPolicy policy = ImportErrorPolicy.Stop, string? token = null, long? maxRows = null) =>
        new(session, "table/main/t", path, new ImportFileOptions(ImportFormat.Csv),
            [new ImportColumnMapping(0, "id"), new ImportColumnMapping(1, "name"), new ImportColumnMapping(2, "price")],
            policy, 2, maxRows, 5, token);

    private async Task<ImportReportDto> ConfirmAndRunAsync(ImportRequest request)
    {
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        Assert.NotNull(asked.Value.Confirmation);
        return (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct)).Value;
    }

    [Fact]
    public async Task FirstCall_OnlyAnalyses_AndTheTokenThenImportsEverythingInOneTransaction()
    {
        var (id, session) = Open();
        var path = File("id,name,price\n1,Ana,10.50\n2,Bia,\n3,,3\n");

        var asked = await UseCase().ExecuteAsync(Request(id, path), null, Ct);

        var analysis = asked.Value.Analysis!;
        Assert.False(asked.Value.Applied);
        Assert.Equal(3, analysis.RowsRead);
        Assert.Equal(3, analysis.RowsValid);
        Assert.Equal(["photo"], analysis.DefaultColumns);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
        Assert.Empty(_audit.Items);

        var report = (await UseCase().ExecuteAsync(Request(id, path, token: asked.Value.Confirmation!.Token), null, Ct)).Value;

        Assert.True(report.Applied);
        Assert.Equal(3, report.RowsInserted);
        Assert.Equal((1, 1, 0), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(["insert id=1,name=Ana,price=10.50", "insert id=2,name=Bia,price=", "insert id=3,name=,price=3"], _connector.Commands.Select(c => c.Text));
        var audited = Assert.Single(_audit.Items);
        Assert.Equal("data.import", audited.Operation);
        Assert.Equal(AuditOutcome.Succeeded, audited.Outcome);
    }

    [Theory]
    [InlineData(true, new[] { "import" })]
    [InlineData(false, new[] { "analyze", "import" })]
    public async Task AConfirmedImport_AnalysesTheFileAgainOnlyWithoutATransaction(bool transactions, string[] stages)
    {
        var (id, _) = Open(transactions: transactions);
        var request = Request(id, File("id,name,price\n1,Ana,1\n2,Bia,2\n"));
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        var progress = new RecordingProgress();

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, progress, Ct)).Value;

        Assert.True(report.Applied);
        Assert.Equal(2, report.RowsInserted);
        Assert.Equal(2, report.Analysis!.RowsRead);
        Assert.Equal(stages, progress.Stages);
    }

    private sealed class RecordingProgress : IProgress<OperationProgress>
    {
        public List<string> Stages { get; } = [];

        public void Report(OperationProgress value) => Stages.Add(value.Stage);
    }

    [Fact]
    public async Task ATokenOfAnotherFileOrMapping_IsNotAccepted()
    {
        var (id, _) = Open();
        var path = File("id,name,price\n1,Ana,1\n");
        var asked = await UseCase().ExecuteAsync(Request(id, path), null, Ct);
        var token = asked.Value.Confirmation!.Token;

        System.IO.File.WriteAllText(path, "id,name,price\n1,Ana,1\n2,Bia,2\n");
        var changedFile = await UseCase().ExecuteAsync(Request(id, path, token: token), null, Ct);
        Assert.NotNull(changedFile.Value.Confirmation);

        var asked2 = await UseCase().ExecuteAsync(Request(id, path), null, Ct);
        var other = Request(id, path, token: asked2.Value.Confirmation!.Token) with { Mapping = [new ImportColumnMapping(0, "id")] };
        Assert.NotNull((await UseCase().ExecuteAsync(other, null, Ct)).Value.Confirmation);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Stop_ReportsConversionErrorsWithoutValues_AndNeverAsksForConfirmation()
    {
        var (id, _) = Open();
        var path = File("id,name,price\n1,Ana,abc\n2,Bia,2\n");

        var result = await UseCase().ExecuteAsync(Request(id, path), null, Ct);

        var report = result.Value;
        Assert.False(report.Applied);
        Assert.Equal("import.rows_invalid", report.ErrorCode);
        Assert.Null(report.Confirmation);
        var error = Assert.Single(report.Analysis!.Errors);
        Assert.Equal(("price", "edit.value_invalid", 1), (error.Column, error.Code, error.Count));
        Assert.Equal([2L], error.FirstLines);
        Assert.DoesNotContain("abc", System.Text.Json.JsonSerializer.Serialize(report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Skip_ImportsTheValidRows_AndCountsTheOthers()
    {
        var (id, _) = Open();
        var path = File("id,name,price\n1,Ana,abc\n2,Bia,2\n3,Caio\n4,Dora,4\n");

        var report = await ConfirmAndRunAsync(Request(id, path, ImportErrorPolicy.Skip));

        Assert.True(report.Applied);
        Assert.Equal((4, 2, 2), (report.RowsRead, report.RowsInserted, report.RowsSkipped));
        Assert.Equal(["import.field_count", "edit.value_invalid"], report.Analysis!.Errors.Select(e => e.Code).OrderDescending());
    }

    [Fact]
    public async Task SkipPastMaxErrors_Fails_AndMaxRowsTruncates()
    {
        var (id, _) = Open();
        var bad = File("id,name,price\n" + string.Concat(Enumerable.Range(1, 6).Select(i => $"{i},x,bad\n")), "bad.csv");
        var tooMany = await UseCase().ExecuteAsync(Request(id, bad, ImportErrorPolicy.Skip), null, Ct);
        Assert.Equal("import.too_many_errors", tooMany.Value.ErrorCode);

        var path = File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n", "rows.csv");
        var asked = await UseCase().ExecuteAsync(Request(id, path, maxRows: 2), null, Ct);
        Assert.True(asked.Value.Analysis!.Truncated);
        Assert.Equal(2, asked.Value.Analysis.RowsRead);
    }

    [Fact]
    public async Task ADatabaseError_UndoesEverything_EvenWhenSkipping()
    {
        var (id, session) = Open();
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(++calls == 2
            ? Result<QueryExecutionResult>.Failure(Error.Validation("db.constraint", "Duplicate key."))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));
        var path = File("id,name,price\n1,Ana,1\n2,Bia,2\n3,Caio,3\n");

        var report = await ConfirmAndRunAsync(Request(id, path, ImportErrorPolicy.Skip));

        Assert.False(report.Applied);
        Assert.Equal("db.constraint", report.ErrorCode);
        Assert.Equal(3L, report.FailedLine);
        Assert.Equal(0, report.RowsInserted);
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task Cancellation_UndoesTheTransaction()
    {
        var (id, session) = Open();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var calls = 0;
        _connector.OnExecute = (_, _) =>
        {
            if (++calls == 2)
            {
                cts.Cancel();
            }

            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));
        };
        var path = File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n4,d,4\n");
        var request = Request(id, path);
        var asked = await UseCase().ExecuteAsync(request, null, Ct);

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, cts.Token);

        Assert.True(result.IsCancelled);
        Assert.Equal(1, session.Rollbacks);
        Assert.Equal(0, session.Commits);
    }

    [Fact]
    public async Task Production_MarksTheSummary_AndReadOnlyBlocksAndAudits()
    {
        var (prod, _) = Open(EnvironmentKind.Production);
        var path = File("id,name,price\n1,Ana,1\n");
        var asked = await UseCase().ExecuteAsync(Request(prod, path), null, Ct);
        Assert.True(asked.Value.Confirmation!.Production);
        Assert.True(asked.Value.Analysis!.Production);

        var (readOnly, session) = Open(readOnly: true);
        var blocked = await UseCase().ExecuteAsync(Request(readOnly, path), null, Ct);
        Assert.True(blocked.IsFailure);
        Assert.Equal("query.read_only_violation", blocked.Error!.Code);
        Assert.Equal(0, session.Begins);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task Rows_AreSentInMultiRowInserts_AndTheCountsStayExact()
    {
        _connector.InsertBatchRows = 2;
        var (id, session) = Open();
        var path = File("id,name,price\n1,Ana,1\n2,Bia,2\n3,Cid,3\n4,Dai,4\n5,Eva,5\n");

        var report = await ConfirmAndRunAsync(Request(id, path));

        Assert.True(report.Applied);
        Assert.Equal(5, report.RowsInserted);
        Assert.Equal(3, _connector.Commands.Count);
        Assert.Equal(1, session.Commits);
    }

    [Fact]
    public async Task AFailingBatch_UndoesEverythingAndNamesTheFirstLineOfTheBatch()
    {
        _connector.InsertBatchRows = 2;
        var (id, session) = Open();
        var calls = 0;
        _connector.OnExecute = (_, _) => ++calls == 2
            ? Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Validation("db.fail", "no")))
            : Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));
        var path = File("id,name,price\n1,Ana,1\n2,Bia,2\n3,Cid,3\n4,Dai,4\n");

        var report = await ConfirmAndRunAsync(Request(id, path));

        Assert.False(report.Applied);
        Assert.Equal("db.fail", report.ErrorCode);
        Assert.Equal(4, report.FailedLine);
        Assert.Equal(1, session.Rollbacks);
    }

    [Fact]
    public async Task WithoutTransactions_ItStillAsks_AndTheReportIsNotTransactional()
    {
        var (id, session) = Open(transactions: false);
        var path = File("id,name,price\n1,Ana,1\n");

        var report = await ConfirmAndRunAsync(Request(id, path));

        Assert.True(report.Applied);
        Assert.False(report.Transactional);
        Assert.Equal(0, session.Begins);
    }

    [Theory]
    [InlineData]
    [InlineData("0:nope")]
    [InlineData("0:id", "1:id")]
    [InlineData("0:id", "1:ID")]
    [InlineData("3:name")]
    [InlineData("-1:name")]
    public async Task ABadMapping_IsRefused(params string[] mapping)
    {
        var (id, _) = Open();
        var path = File("id,name,price\n1,Ana,1\n");

        var result = await UseCase().ExecuteAsync(Request(id, path) with
        {
            Mapping = [.. mapping.Select(m => m.Split(':')).Select(m => new ImportColumnMapping(int.Parse(m[0], System.Globalization.CultureInfo.InvariantCulture), m[1]))],
        }, null, Ct);

        Assert.Equal("import.mapping_invalid", result.Error?.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Preview_ShowsRows_AndSuggestsTheMappingByName()
    {
        var (id, _) = Open();
        var path = File("ID,Name,other\n1,Ana,x\n2,Bia,y\n");
        var preview = new PreviewImportUseCase(_sessions, Readers);

        var result = await preview.ExecuteAsync(new ImportPreviewRequest(id, "table/main/t", path, new ImportFileOptions(ImportFormat.Csv), 1), Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["ID", "Name", "other"], result.Value.SourceColumns);
        Assert.Single(result.Value.Rows);
        Assert.Equal([("id", 0), ("name", 1)], result.Value.SuggestedMapping.Select(m => (m.TargetColumn, m.SourceIndex)));
        Assert.True(result.Value.TargetColumns.Single(c => c.Name == "photo").Mappable);
    }

    [Fact]
    public async Task ARelativeOrMissingPath_IsRefused()
    {
        var (id, _) = Open();

        Assert.Equal("import.path_invalid", (await UseCase().ExecuteAsync(Request(id, "data.csv"), null, Ct)).Error!.Code);
        Assert.Equal("import.file_unreadable", (await UseCase().ExecuteAsync(Request(id, Path.Combine(_dir, "none.csv")), null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task AnUnexpectedException_StillUndoesTheTransaction()
    {
        var (id, session) = Open();
        var request = Request(id, File("id,name,price\n1,Ana,1\n"));
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        _connector.OnExecute = (_, _) => throw new InvalidCastException("driver");

        await Assert.ThrowsAsync<InvalidCastException>(
            () => UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct));

        Assert.False(session.InTransaction);
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task ACommitThatFails_ReportsNoRow_AndLeavesNoTransactionOpen()
    {
        var (id, session) = Open();
        session.FailCommitWith = Error.Conflict("db.serialization", "Retry.");

        var report = await ConfirmAndRunAsync(Request(id, File("id,name,price\n1,Ana,1\n")));

        Assert.Equal((false, 0L, "db.serialization"), (report.Applied, report.RowsInserted, report.ErrorCode));
        Assert.False(session.InTransaction);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsReportedAsUnknown_NeverAsUndone()
    {
        var (id, session) = Open();
        session.FailCommitWith = new Error("db.timeout", "late", ErrorCategory.Timeout);
        var request = Request(id, File("id,name,price\n1,Ana,1\n"));
        var asked = await UseCase().ExecuteAsync(request, null, Ct);

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct);

        Assert.Equal("transaction.commit_unknown", result.Error!.Code);
        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task AnInsertThatWritesFewerRowsThanSent_UndoesEverything()
    {
        _connector.InsertBatchRows = 3;
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));
        var (id, session) = Open();

        var report = await ConfirmAndRunAsync(Request(id, File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n")));

        Assert.Equal((false, 0L, "import.row_not_inserted"), (report.Applied, report.RowsInserted, report.ErrorCode));
        Assert.Equal((0, 1), (session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task WithoutTransactions_AFailureSaysHowManyRowsStay()
    {
        var (id, _) = Open(transactions: false);
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(++calls == 3
            ? Result<QueryExecutionResult>.Failure(Error.Validation("db.constraint", "Duplicate key."))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));

        var report = await ConfirmAndRunAsync(Request(id, File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n4,d,4\n")));

        Assert.Equal((false, 2L, 4L), (report.Applied, report.RowsInserted, report.FailedLine));
        Assert.False(report.Transactional);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task TheToken_IsUsedOnce_AndExpires()
    {
        var (id, _) = Open();
        var request = Request(id, File("id,name,price\n1,Ana,1\n"));
        var token = (await UseCase().ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;
        Assert.True((await UseCase().ExecuteAsync(request with { ConfirmationToken = token }, null, Ct)).Value.Applied);
        Assert.NotNull((await UseCase().ExecuteAsync(request with { ConfirmationToken = token }, null, Ct)).Value.Confirmation);
        Assert.Single(_connector.Commands);

        var late = (await UseCase().ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.NotNull((await UseCase().ExecuteAsync(request with { ConfirmationToken = late }, null, Ct)).Value.Confirmation);
        Assert.Single(_connector.Commands);
    }

    [Fact]
    public async Task MaxErrors_IsInclusive()
    {
        var (id, _) = Open();
        var path = File("id,name,price\n" + string.Concat(Enumerable.Range(1, 5).Select(i => $"{i},x,bad\n")) + "6,ok,1\n");

        var asked = await UseCase().ExecuteAsync(Request(id, path, ImportErrorPolicy.Skip), null, Ct);

        Assert.Equal(5, asked.Value.Analysis!.RowsInvalid);
        Assert.NotNull(asked.Value.Confirmation);
    }

    [Fact]
    public async Task APartialImport_CancelledBeforeTheCommitOfABatch_LeavesNoTransactionOpen()
    {
        var (id, session) = Open();
        var request = Request(id, File("id,name,price\n1,a,1\n2,b,2\n"), ImportErrorPolicy.Partial);
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        using var user = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _connector.OnExecute = (command, _) =>
        {
            // The row goes in, and the user gives up before the commit.
            user.Cancel();
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
        };

        await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, user.Token);

        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task APartialImport_KeepsWhatTheDatabaseAccepts_AndListsEveryOtherRow()
    {
        _connector.InsertBatchRows = 2;
        _connector.OnExecute = (command, _) => Task.FromResult(command.Text.Contains("name=dup", StringComparison.Ordinal)
            ? Result<QueryExecutionResult>.Failure(Error.Validation("db.constraint", "Duplicate key."))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
        var (id, session) = Open();
        var path = File("id,name,price\n1,a,1\n2,dup,2\n3,c,x\n4,d,4\n");
        var request = Request(id, path, ImportErrorPolicy.Partial);

        var report = await ConfirmAndRunAsync(request);

        Assert.True(report.Applied);
        Assert.Equal((4L, 2L), (report.RowsRead, report.RowsInserted));
        Assert.Equal([2L, 5L], report.InsertedLines!.Order());
        Assert.Equal([(3L, "", "Duplicate key."), (4L, "price")], report.Failures!.OrderBy(f => f.Line)
            .Select(f => f.Column.Length == 0 ? (object)(f.Line, f.Column, f.Reason) : (f.Line, f.Column)));
        Assert.False(session.InTransaction);

        var output = Path.Combine(_dir, "report.csv");
        var labels = new ImportReportLabels(["total"], "line", "status", "reason", "in", "out", "unread");
        var export = new ExportImportReportUseCase(_sessions, Readers, Writers);
        var saved = await export.ExecuteAsync(new ImportReportExportRequest(id, request, report, ImportReportFormat.Csv, output, labels), Ct);

        Assert.True(saved.IsSuccess, saved.Error?.Message);
        var lines = await System.IO.File.ReadAllLinesAsync(output, Ct);
        Assert.Equal(5, lines.Length);
        Assert.Contains("3,out,Duplicate key.,2,dup,2", lines);
        Assert.Contains("2,in,,1,a,1", lines);

        System.IO.File.AppendAllText(path, "5,e,5\n");
        var changed = await export.ExecuteAsync(new ImportReportExportRequest(id, request, report, ImportReportFormat.Txt, output, labels), Ct);
        Assert.Equal("import.report_file_changed", changed.Error!.Code);
    }

    [Fact]
    public async Task TheReportOfAnImport_NeverReplacesTheImportedFile_NorLeavesAPartOfItself()
    {
        var (id, _) = Open();
        var path = File("id,name,price\n1,a,1\n2,\"b\nc\td\",2\n");
        var request = Request(id, path);
        var report = await ConfirmAndRunAsync(request);
        var labels = new ImportReportLabels(["total"], "line", "status", "reason", "in", "out", "unread");
        var export = new ExportImportReportUseCase(_sessions, Readers, Writers);
        Task<Result<Unit>> SaveAsync(string output, CancellationToken token) =>
            export.ExecuteAsync(new ImportReportExportRequest(id, request, report, ImportReportFormat.Txt, output, labels), token);

        foreach (var refused in new[] { path, Path.Combine(_dir, ".", Path.GetFileName(path)), "report.txt", " " })
        {
            Assert.Equal("import.report_path_invalid", (await SaveAsync(refused, Ct)).Error?.Code);
        }

        // A folder is where the report should go.
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "taken")).FullName;
        Assert.Equal("import.report_unwritable", (await SaveAsync(folder, Ct)).Error?.Code);
        var before = Directory.GetFiles(_dir);

        var output = Path.Combine(_dir, "report.txt");
        Assert.True((await SaveAsync(output, Ct)).IsSuccess);

        // A line break or a tab inside a value does not make another line or column.
        Assert.Equal(["total", "", "line\tstatus\treason\tid\tname\tprice"], (await System.IO.File.ReadAllLinesAsync(output, Ct))[..3]);
        Assert.Equal(["1\ta\t1", "2\tb c d\t2"], (await System.IO.File.ReadAllLinesAsync(output, Ct))[3..].Select(l => string.Join('\t', l.Split('\t')[3..])));
        Assert.Equal(before.Append(output).Order(), Directory.GetFiles(_dir).Order());
    }

    [Theory]
    [InlineData(ImportErrorPolicy.Stop)]
    [InlineData(ImportErrorPolicy.Partial)]
    public async Task AnInsertCancelledByTheServer_IsNeverAnException_AndLeavesNoTransactionOpen(ImportErrorPolicy policy)
    {
        var (id, session) = Open();
        var request = Request(id, File("id,name,price\n1,a,1\n2,b,2\n"), policy);
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(++calls == 2
            ? Result<QueryExecutionResult>.Cancelled()
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct);

        if (policy == ImportErrorPolicy.Partial)
        {
            // The first row was committed on its own: the report has to say so.
            Assert.Equal((false, "import.cancelled", 1L), (result.Value.Applied, result.Value.ErrorCode, result.Value.RowsInserted));
        }
        else
        {
            Assert.True(result.IsCancelled);
        }

        Assert.False(session.InTransaction);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task APartialImport_WhoseCommitAnswerIsLost_StopsThere_AndNeverSendsTheRowsAgain()
    {
        _connector.InsertBatchRows = 2;
        var (id, session) = Open();
        session.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);

        var report = await ConfirmAndRunAsync(Request(id, File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n4,d,4\n"), ImportErrorPolicy.Partial));

        Assert.Equal((false, "transaction.commit_unknown", 0L), (report.Applied, report.ErrorCode, report.RowsInserted));
        Assert.Single(_connector.Commands);
        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task APartialImport_WithoutTransactions_SendsOneRowAtATime()
    {
        _connector.InsertBatchRows = 100;
        var (id, _) = Open(transactions: false);

        var report = await ConfirmAndRunAsync(Request(id, File("id,name,price\n1,a,1\n2,b,2\n3,c,3\n"), ImportErrorPolicy.Partial));

        Assert.Equal((true, 3L), (report.Applied, report.RowsInserted));
        Assert.Equal(3, _connector.Commands.Count);
    }

    [Fact]
    public async Task ANumberWithMoreDigitsThanADecimal_IsAnError_NotRounded()
    {
        var (id, _) = Open();

        var asked = await UseCase().ExecuteAsync(Request(id, File("id,name,price\n1,a,12345678901234567890123456789.55\n")), null, Ct);

        Assert.Equal("import.rows_invalid", asked.Value.ErrorCode);
        Assert.Equal(("price", "edit.value_invalid"), (asked.Value.Analysis!.Errors[0].Column, asked.Value.Analysis.Errors[0].Code));
    }

    [Theory]
    [InlineData(0, 5, null)]
    [InlineData(10_001, 5, null)]
    [InlineData(2, -1, null)]
    [InlineData(2, 5, 0L)]
    public async Task ARequestOutOfTheLimits_IsRefused(int batch, int errors, long? rows)
    {
        var (id, _) = Open();
        var request = Request(id, File("id,name,price\n1,a,1\n")) with { BatchSize = batch, MaxErrors = errors, MaxRows = rows };

        Assert.Equal("import.request_invalid", (await UseCase().ExecuteAsync(request, null, Ct)).Error!.Code);
    }
}
