using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.DataGeneration;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Engines.DataGeneration;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>
/// What the generator of data says stayed in the database (RF-MDA-036, ADR-MDA-077) when a commit, a command or the connection
/// fails, which the real databases of the integration tests do not show. The two tables are independent: one group each.
/// </summary>
public sealed class GenerateDataTests
{
    private static readonly CapabilityDescriptor[] Everything =
    [
        new(CapabilityKeys.SchemaRead, CapabilityState.Complete), new(CapabilityKeys.DataEdit, CapabilityState.Complete),
        new(CapabilityKeys.DataImport, CapabilityState.Complete), new(CapabilityKeys.Transactions, CapabilityState.Complete),
    ];

    private readonly FakeConnector _connector = new() { InsertBatchRows = 2, CountRows = () => 0 };
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly ServiceProvider _engine = new ServiceCollection().AddMdaDataGeneration().BuildServiceProvider();

    public GenerateDataTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Schema = new SchemaSnapshot("fake", null, "db", [Table("a"), Table("b")], []);
        _connector.ChildrenOf = parent => parent is null
            ? [Object("table/a", "a", DatabaseObjectKind.Table), Object("table/b", "b", DatabaseObjectKind.Table)]
            : [Object(parent + "/name", "name", DatabaseObjectKind.Column)];
        _connector.OnExecute = (command, _) => Task.FromResult(Written(command));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DatabaseObject Object(string id, string name, DatabaseObjectKind kind) =>
        new(id, name, kind, null, null, "VARCHAR(20)", null, false, null, new Dictionary<string, string?>());

    private static SchemaTable Table(string name) =>
        new(null, name, [new SchemaColumn("name", "VARCHAR", AdminColumnType.Text, 20, null, null, false, null, false)], null, [], [], [], []);

    private static Result<QueryExecutionResult> Written(DatabaseCommand command) =>
        new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null);

    private GenerateDataUseCase UseCase() => new(
        _sessions,
        new GenerationAnalysis(_engine.GetRequiredService<IGenerationPlanner>(), SqlEngine.Classifier, new QueryExecutionLimits()),
        _engine.GetRequiredService<IRowGeneratorFactory>(),
        _security.GetRequiredService<IRiskEvaluator>(),
        _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(new InMemoryPreferenceRepository()), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits(), _time, NullLogger<GenerateDataUseCase>.Instance);

    private (GenerationRequest Request, FakeSession Session) Open(bool transactions = true)
    {
        var handle = _sessions.Add(_connector, false, [.. Everything.Where(c => transactions || c.Key != CapabilityKeys.Transactions)]);
        return (new GenerationRequest(handle.Session.Descriptor.SessionId.Value,
            [new GenerationTableChoice(null, "a", Rows: 4), new GenerationTableChoice(null, "b", Rows: 4)], 1), (FakeSession)handle.Session);
    }

    private async Task<GenerationReportDto> RunAsync(GenerationRequest request, CancellationToken? token = null)
    {
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        Assert.Empty(_connector.Commands);
        return (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, token ?? Ct)).Value;
    }

    private static (string, long, GenerationStatus)[] Summary(GenerationReportDto report) => [.. report.Results.Select(r => (r.Table, r.Rows, r.Status))];

    [Fact]
    public async Task EachIndependentTable_HasItsOwnTransaction()
    {
        var (request, session) = Open();

        var report = await RunAsync(request);

        Assert.True(report.Applied);
        Assert.Equal((2, 2, 0), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(4, _connector.Commands.Count);
        Assert.Equal(2, _audit.Items.Count(e => e.Outcome == AuditOutcome.Succeeded));
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsUnknown_AndNothingElseRuns()
    {
        var (request, session) = Open();
        session.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);

        var report = await RunAsync(request);

        Assert.Equal((GenerationStatus.Unknown, GenerationStatus.NotStarted), (report.Results[0].Status, report.Results[1].Status));
        Assert.Equal("transaction.commit_unknown", report.Results[0].ErrorCode);
        Assert.Equal(1, session.Begins);
    }

    [Fact]
    public async Task ACommitTheDatabaseRefuses_UndoesTheGroup_AndTheOtherRuns()
    {
        var (request, session) = Open();
        session.FailCommitWith = new Error("db.constraint", "deferred", ErrorCategory.Constraint);
        session.OnCommit = () => session.FailCommitWith = session.Rollbacks == 0 ? session.FailCommitWith : null;

        var report = await RunAsync(request);

        Assert.Equal([("a", 0L, GenerationStatus.Failed), ("b", 4L, GenerationStatus.Completed)], Summary(report));
        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task WithoutTransactions_ItStopsAtTheFirstFailure_AndSaysWhatStayed()
    {
        var (request, _) = Open(transactions: false);
        _connector.OnExecute = (command, _) => Task.FromResult(_connector.Commands.Count == 2
            ? new Error("db.constraint", "refused", ErrorCategory.Constraint)
            : Written(command));

        var report = await RunAsync(request);

        Assert.Equal([("a", 2L, GenerationStatus.Failed), ("b", 0L, GenerationStatus.NotStarted)], Summary(report));
        Assert.Equal(2, _connector.Commands.Count);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(null)]
    public async Task AnInsertThatDoesNotWriteEveryRow_UndoesTheGroup(long? affected)
    {
        var (request, session) = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], affected, TimeSpan.Zero, null)));

        var report = await RunAsync(request);

        Assert.All(report.Results, r => Assert.Equal((GenerationStatus.Failed, 0L, "generate.row_not_inserted"), (r.Status, r.Rows, r.ErrorCode)));
        Assert.Equal((0, 2), (session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task ALostConnection_StopsEverything()
    {
        var (request, session) = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(new Error("db.connection_lost", "dropped", ErrorCategory.Network)));

        var report = await RunAsync(request);

        Assert.Equal((GenerationStatus.Failed, GenerationStatus.NotStarted), (report.Results[0].Status, report.Results[1].Status));
        Assert.Equal(1, session.Begins);
    }

    [Fact]
    public async Task TheSameToken_DoesNotRunTwice_NorAnotherPlan()
    {
        var (request, _) = Open();
        var token = (await UseCase().ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;

        var other = (await UseCase().ExecuteAsync(request with { Seed = 2, ConfirmationToken = token }, null, Ct)).Value;

        Assert.NotNull(other.Confirmation);
        Assert.Empty(_connector.Commands);

        var second = request with { ConfirmationToken = (await UseCase().ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token };
        Assert.True((await UseCase().ExecuteAsync(second, null, Ct)).Value.Applied);
        Assert.NotNull((await UseCase().ExecuteAsync(second, null, Ct)).Value.Confirmation);
        Assert.Equal(4, _connector.Commands.Count);
    }

    [Fact]
    public async Task WithTheTransactionOfTheUserOpen_NothingRuns()
    {
        var (request, session) = Open();
        _sessions.Handles.Values.Single().Transaction.Opened(DateTimeOffset.UnixEpoch);

        Assert.Equal("session.transaction_open", (await UseCase().ExecuteAsync(request, null, Ct)).Error!.Code);
        Assert.Equal(0, session.Begins);
    }

    [Theory]
    [InlineData("missing", 5, "generate.table_not_found")]
    [InlineData("a", GenerationLimits.MaxRows, "generate.too_many_rows")]
    public async Task ABatchOutOfTheLimits_IsRefused(string table, int rows, string code)
    {
        var (request, _) = Open();

        var result = await UseCase().ExecuteAsync(
            request with { Tables = [new GenerationTableChoice(null, table, Rows: rows), new GenerationTableChoice(null, "b", Rows: 1)] }, null, Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }
}
