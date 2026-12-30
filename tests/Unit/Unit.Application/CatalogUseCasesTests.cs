using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Catalog;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Catalog actions and saved tasks (RF-MDA-012 to 015, ADR-MDA-071).</summary>
public sealed class CatalogUseCasesTests
{
    private const string Password = "s3cr'et";

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;

    public CatalogUseCasesTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Catalog = new Folder();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CatalogUseCases Catalog() => new(
        _sessions, SqlEngine.Classifier, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits());

    private Guid Open(bool readOnly = false) => _sessions.Add(_connector, readOnly, []).Session.Descriptor.SessionId.Value;

    private static CatalogActionRequest Create(Guid session, string? token = null) => new(
        session, CatalogFolderKind.Subscriptions, CatalogActionKind.Create, null,
        new Dictionary<string, string> { ["password"] = Password }, token);

    [Fact]
    public async Task Preview_MasksThePassword_AndRunsNothing()
    {
        var preview = (await Catalog().PreviewAsync(Create(Open()), Ct)).Value;

        Assert.Equal("CREATE SUBSCRIPTION s PASSWORD '********'", preview.Script);
        Assert.NotNull(preview.Confirmation);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Execute_AsksForConfirmation_ThenRunsOnce_AndAuditsWithoutText()
    {
        var session = Open();
        var asked = await Catalog().ExecuteAsync(Create(session), Ct);
        Assert.False(asked.Value.Applied);
        Assert.Empty(_connector.Commands);

        var token = asked.Value.Confirmation!.Token;
        var done = await Catalog().ExecuteAsync(Create(session, token), Ct);
        var again = await Catalog().ExecuteAsync(Create(session, token), Ct);

        Assert.True(done.Value.Applied);
        Assert.False(again.Value.Applied);
        Assert.Single(_connector.Commands);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal((AuditOutcome.Succeeded, "catalog.subscriptions.create"), (audited.Outcome, audited.Operation));
        Assert.DoesNotContain("s3cr", audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadOnly_BlocksAndAudits()
    {
        var session = Open(readOnly: true);

        Assert.True((await Catalog().PreviewAsync(Create(session), Ct)).Value.Blocked);
        var run = await Catalog().ExecuteAsync(Create(session), Ct);

        Assert.Equal("query.read_only_violation", run.Error!.Code);
        Assert.Empty(_connector.Commands);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task AServerErrorThatEchoesThePassword_IsScrubbed()
    {
        _connector.OnExecute = (command, _) => Task.FromResult<Result<QueryExecutionResult>>(Error.Validation("x.failed", "near " + command.Text));
        var session = Open();
        var asked = await Catalog().ExecuteAsync(Create(session), Ct);

        var run = await Catalog().ExecuteAsync(Create(session, asked.Value.Confirmation!.Token), Ct);

        Assert.DoesNotContain("s3cr", run.Value.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACopyOnlyAction_IsShown_AndNeverRun()
    {
        _connector.Catalog = new Folder { CopyOnly = true };
        var session = Open(readOnly: true);

        var preview = (await Catalog().PreviewAsync(Create(session), Ct)).Value;
        var run = await Catalog().ExecuteAsync(Create(session), Ct);

        Assert.True(preview.CopyOnly);
        Assert.Null(preview.Confirmation);
        Assert.Equal("catalog.copy_only", run.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task ADriverAction_AsksForConfirmation_ThenRunsThroughTheDriver()
    {
        var folder = new Folder { Driver = true };
        _connector.Catalog = folder;
        var session = Open();

        var asked = await Catalog().ExecuteAsync(Create(session), Ct);
        Assert.Equal(0, folder.DriverRuns);
        var done = await Catalog().ExecuteAsync(Create(session, asked.Value.Confirmation!.Token), Ct);

        Assert.True(done.Value.Applied);
        Assert.Equal((1, 1), (folder.DriverRuns, _sessions.OptionReads));
        Assert.Empty(_connector.Commands);
        Assert.Equal("catalog.subscriptions.create", Assert.Single(_audit.Items).Operation);
    }

    [Fact]
    public async Task ATask_WithCredentials_OrARepeatedName_IsRefused()
    {
        var repository = new Tasks();
        var tasks = new SavedTaskUseCases(repository, new Detector());
        var connection = Guid.NewGuid();

        var saved = await tasks.SaveAsync(new SavedTaskDto(Guid.Empty, connection, " Count ", SavedTaskKind.Script, "SELECT 1"), Ct);
        var repeated = await tasks.SaveAsync(new SavedTaskDto(Guid.Empty, connection, "count", SavedTaskKind.Script, "SELECT 2"), Ct);
        var secret = await tasks.SaveAsync(new SavedTaskDto(Guid.Empty, connection, "user", SavedTaskKind.Script, "PASSWORD 'x'"), Ct);

        Assert.Equal("Count", saved.Value.Name);
        Assert.NotEqual(Guid.Empty, saved.Value.Id);
        Assert.Equal("task.duplicate", repeated.Error!.Code);
        Assert.Equal("task.credential", secret.Error!.Code);
        Assert.Single(repository.Items);
    }

    private sealed class Folder : ICatalogProvider
    {
        public bool CopyOnly { get; init; }

        public bool Driver { get; init; }

        public int DriverRuns { get; private set; }

        public IReadOnlyList<CatalogFolder> Folders =>
        [
            new(CatalogFolderKind.Subscriptions, CatalogGroup.Database,
                [new CatalogAction(CatalogActionKind.Create, false, false, [new CatalogParameter("password", CatalogParameterType.Secret)]) { CopyOnly = CopyOnly }]),
        ];

        public bool RunsThroughDriver(CatalogFolderKind folder, CatalogActionKind action) => Driver;

        public Task<Result<Unit>> RunThroughDriverAsync(
            ConnectionOptions options, CatalogFolderKind folder, CatalogActionKind action, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
        {
            DriverRuns++;
            return Task.FromResult(Result<Unit>.Success(Unit.Value));
        }

        public Task<Result<CatalogListing>> ListAsync(IDatabaseSession session, CatalogFolderKind folder, CancellationToken cancellationToken) =>
            Task.FromResult(Result<CatalogListing>.Success(new CatalogListing([], false)));

        public Task<Result<string?>> GetDefinitionAsync(IDatabaseSession session, CatalogFolderKind folder, CatalogItem item, CancellationToken cancellationToken) =>
            Task.FromResult(Result<string?>.Success(null));

        public Result<CatalogScript> BuildAction(
            CatalogFolderKind folder, CatalogActionKind action, CatalogItem? item, IReadOnlyDictionary<string, string> values) =>
            new CatalogScript(
                "CREATE SUBSCRIPTION s PASSWORD '" + values["password"].Replace("'", "''", StringComparison.Ordinal) + "'",
                "CREATE SUBSCRIPTION s PASSWORD '********'", false, "s");
    }

    private sealed class Detector : ISqlCredentialDetector
    {
        public bool MayContainCredentials(string sql) => sql.Contains("PASSWORD", StringComparison.Ordinal);
    }

    private sealed class Tasks : ISavedTaskRepository
    {
        public List<SavedTaskDto> Items { get; } = [];

        public Task<Result<IReadOnlyList<SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<SavedTaskDto>>.Success(Items.Where(t => t.ConnectionId == connectionId).ToArray()));

        public Task<Result<Unit>> SaveAsync(SavedTaskDto task, CancellationToken cancellationToken)
        {
            Items.RemoveAll(t => t.Id == task.Id);
            Items.Add(task);
            return Task.FromResult(Result<Unit>.Success(Unit.Value));
        }

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            Items.RemoveAll(t => t.Id == id);
            return Task.FromResult(Result<Unit>.Success(Unit.Value));
        }
    }
}
