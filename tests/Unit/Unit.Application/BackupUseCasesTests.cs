using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Backup and restore: confirmation, cleanup, read-only refusal, audit and history (RF-MDA-054, ADR-MDA-046).</summary>
public sealed class BackupUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly MemoryBackupRuns _runs = new();
    private readonly IServiceProvider _security;
    private readonly FakeToolRunner _programs = new();
    private readonly InMemoryConnectionProfileRepository _profiles = new();
    private readonly InMemorySecretStore _secrets = new();

    public BackupUseCasesTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Backup = new StubBackup();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BackupUseCases UseCases() => new(
        _sessions, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        _runs, _programs, new NoPackages(), _profiles, new StoreCredentialSource(_secrets), new DirectTransport(), _preferences, new QueryExecutionLimits(), _time);

    private Guid Open(bool readOnly = false)
    {
        _sessions.Environment = EnvironmentKind.Test;
        return _sessions.Add(_connector, readOnly).Session.Descriptor.SessionId.Value;
    }

    [Fact]
    public async Task Preview_ListsTheCommandsInOrder_WithoutRunningThem()
    {
        var preview = (await UseCases().PreviewAsync(new BackupPreviewRequest(Open(), BackupKinds.Restore, "/b/x.bak"), Ct)).Value;

        Assert.Equal(["before", "restore /b/x.bak", "after"], preview.Steps);
        Assert.True(preview.Destructive);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Run_AsksFirst_ThenRunsSetupMainAndCleanup_AndKeepsHistoryAndAuditWithoutText()
    {
        var session = Open();
        var uc = UseCases();
        var asked = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", null), Ct)).Value;
        Assert.NotNull(asked.Confirmation);
        Assert.Empty(_connector.Commands);

        var done = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", asked.Confirmation!.Token), Ct)).Value;

        Assert.True(done.Done);
        Assert.Equal(["before", "restore /b/x.bak", "after"], _connector.Commands.Select(c => c.Text));
        var run = Assert.Single(_runs.Items);
        Assert.Equal(("restore", "succeeded"), (run.Kind, run.Outcome));
        var audited = Assert.Single(_audit.Items);
        Assert.Equal(("backup.restore", AuditOutcome.Succeeded), (audited.Operation, audited.Outcome));
        Assert.DoesNotContain("restore /b", audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_OfAnotherPath_IsNotAccepted()
    {
        var session = Open();
        var uc = UseCases();
        var asked = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Backup, "/b/a.bak", null), Ct)).Value;

        var again = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Backup, "/b/other.bak", asked.Confirmation!.Token), Ct)).Value;

        Assert.NotNull(again.Confirmation);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task FailedMainCommand_StillSendsTheCleanup_AndIsInTheHistory()
    {
        _connector.OnExecute = (command, _) => Task.FromResult(command.Text.StartsWith("restore", StringComparison.Ordinal)
            ? Result<QueryExecutionResult>.Failure(Error.Validation("x.bad", "bad"))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        var session = Open();
        var uc = UseCases();
        var asked = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", null), Ct)).Value;

        var done = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", asked.Confirmation!.Token), Ct)).Value;

        Assert.False(done.Done);
        Assert.Equal("after", _connector.Commands[^1].Text);
        Assert.Equal("failed", Assert.Single(_runs.Items).Outcome);
    }

    [Fact]
    public async Task ReadOnlyProfile_IsRefusedAndAudited_BeforeAnyCommand()
    {
        var result = await UseCases().RunAsync(new BackupRequest(Open(readOnly: true), BackupKinds.Backup, "/b/a.bak", null), Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(_connector.Commands);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ConnectorWithoutBackup_IsUnsupported()
    {
        _connector.Backup = null;

        var result = await UseCases().PreviewAsync(new BackupPreviewRequest(Open(), BackupKinds.Backup, "/b/a.bak"), Ct);

        Assert.Equal("backup.unsupported", result.Error!.Code);
    }

    private Guid OpenWithProgram()
    {
        _connector.Backup = null;
        _connector.ToolBackup = new StubProgram();
        _sessions.Environment = EnvironmentKind.Test;
        var handle = _sessions.Add(_connector);
        var reference = new SecretReference("memory", "key");
        _secrets.Secrets[reference] = "segredo";
        var profile = ConnectionProfile.Create(
            "c", new ConnectorId("sqlite"), EnvironmentKind.Test, AuthenticationKind.UsernamePassword, "server", "db", "user",
            reference, false, false, 30, _time.GetUtcNow()).Value;
        _profiles.Items[handle.Context.ConnectionId] = profile;
        return handle.Session.Descriptor.SessionId.Value;
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Program_RunsAfterTheConfirmation_AndTheFileOnlyGetsItsNameOnSuccess(int exitCode, bool done)
    {
        var folder = Directory.CreateTempSubdirectory("mda-backup-");
        try
        {
            var path = Path.Combine(folder.FullName, "copy.dump");
            _programs.ExitCode = exitCode;
            var session = OpenWithProgram();
            var uc = UseCases();
            var asked = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Backup, path, null), Ct)).Value;
            Assert.Empty(_programs.Passwords);

            var result = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Backup, path, asked.Confirmation!.Token), Ct)).Value;

            Assert.Equal(done, result.Done);
            Assert.Equal(["segredo"], _programs.Passwords);
            Assert.Equal(done, File.Exists(path));
            Assert.Equal(done ? 1 : 0, folder.GetFiles().Length);
            Assert.Equal(done ? "succeeded" : "failed", Assert.Single(_runs.Items).Outcome);
            Assert.DoesNotContain("copy.dump", Assert.Single(_audit.Items).DetailsJson, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Program_NotFound_IsAnError_BeforeAnyConfirmation()
    {
        _programs.Missing = true;

        var result = await UseCases().RunAsync(new BackupRequest(OpenWithProgram(), BackupKinds.Backup, Path.Combine(Path.GetTempPath(), "x.dump"), null), Ct);

        Assert.Equal("backup.tool_missing", result.Error!.Code);
    }

    private sealed class StubProgram : IToolBackupProvider
    {
        public string Family => "stub";

        public bool CanRestore => true;

        public IReadOnlyList<string> Tools(bool restore) => ["stub-dump"];

        public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null) =>
            new ToolBackupScript(Tools(restore), new ToolInvocation([path], new Dictionary<string, string>(), PasswordVariable: "PW"));
    }

    private sealed class FakeToolRunner : IExternalToolRunner
    {
        public bool Missing { get; set; }

        public int ExitCode { get; set; }

        public List<string> Passwords { get; } = [];

        public string? Find(IReadOnlyList<string> tools, string? folder) => Missing ? null : "/opt/" + tools[0];

        public Task<Result<ToolRunOutcome>> RunAsync(
            string executable, ToolInvocation invocation, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
        {
            Passwords.Add(new string(password.Span));
            File.WriteAllText(invocation.Arguments[0], "data");
            return Task.FromResult(Result<ToolRunOutcome>.Success(new ToolRunOutcome(ExitCode, "boom")));
        }
    }

    private sealed class StubBackup : IBackupProvider
    {
        public bool PathIsOnServer => false;

        public DatabaseCommand? BuildCurrentDatabaseCommand() => null;

        public Result<BackupScript> BuildBackup(string? databaseName, string path) =>
            new BackupScript([], Cmd("backup " + path), null, []);

        public Result<BackupScript> BuildRestore(string? databaseName, string path) =>
            new BackupScript([Cmd("before")], Cmd("restore " + path), null, [Cmd("after")]);

        private static DatabaseCommand Cmd(string text) => new(text, new Dictionary<string, object?>(), null, false);
    }

    [Fact]
    public async Task ClosingTheSessionDuringARestore_StillSendsTheCleanup_AndKeepsTheHistory()
    {
        // The cleanup takes a SQL Server database back to multi-user: it must go even when the restore was cancelled.
        var lifetime = _sessions.Lifetime = new FakeLifetime();
        var cleanupCancelled = true;
        _connector.OnExecute = (command, token) =>
        {
            if (command.Text.StartsWith("restore", StringComparison.Ordinal))
            {
                lifetime.Close();
                return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
            }

            cleanupCancelled = token.IsCancellationRequested;
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        };
        var session = Open();
        var uc = UseCases();
        var asked = (await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", null), Ct)).Value;

        var result = await uc.RunAsync(new BackupRequest(session, BackupKinds.Restore, "/b/x.bak", asked.Confirmation!.Token), Ct);

        Assert.True(result.IsCancelled);
        Assert.Equal("after", _connector.Commands[^1].Text);
        Assert.False(cleanupCancelled);
        Assert.Equal("cancelled", Assert.Single(_runs.Items).Outcome);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
        Assert.Equal(0, lifetime.Active);
    }
}

internal sealed class MemoryBackupRuns : IBackupRunRepository
{
    public List<BackupRun> Items { get; } = [];

    public Task<Result<Unit>> AddAsync(BackupRun run, CancellationToken cancellationToken)
    {
        Items.Add(run);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<BackupRun>>> ListAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<BackupRun>>.Success(Items.AsEnumerable().Reverse().Take(max).ToArray()));

    public Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(0));
}
