using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Appearance;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The table designer never runs a script the user did not confirm, nor any on a read-only connection (ADR-MDA-060).</summary>
public sealed class TableDesignTests
{
    private static readonly CapabilityDescriptor Create = new(CapabilityKeys.AdminTableCreate, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly InMemoryMigrationHistory _history = new();
    private readonly IServiceProvider _security;

    public TableDesignTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        _connector.OnSchemaScript = (change, _) =>
            new SchemaScript([new SchemaScriptStatement($"CREATE TABLE {change.Table.Name} (id int)", change.Table.Name, false)], []);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SchemaTable Table(string name) => new(null, name, [], null, [], [], [], []);

    private static CreateTableRequest Request(Guid session, string name, string? token = null) =>
        new(session, new DesignTableChange(Table(name), null, new Dictionary<string, string>(), false), token);

    private TableDesignUseCases UseCases() => new(
        _sessions, SqlEngine.Classifier, SqlEngine.Splitter, SqlEngine.Dialects, SqlEngine.RiskAnalyzer,
        _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new MigrationRecorder(_history, _time, NullLogger<MigrationRecorder>.Instance), _time, new QueryExecutionLimits());

    private Guid Open(bool readOnly = false, params CapabilityDescriptor[] capabilities) =>
        _sessions.Add(_connector, readOnly, capabilities).Session.Descriptor.SessionId.Value;

    [Fact]
    public async Task TheTokenServesOnce_AndOnlyForTheTableThatWasShown()
    {
        var session = Open(capabilities: Create);
        var shown = (await UseCases().PreviewAsync(Request(session, "a"), Ct)).Value.Confirmation!.Token;
        Assert.Empty(_connector.Commands);

        var other = (await UseCases().ExecuteAsync(Request(session, "b", shown), Ct)).Value;
        Assert.Equal(SyncStatus.ConfirmationRequired, other.Status);
        Assert.Empty(_connector.Commands);

        var token = (await UseCases().PreviewAsync(Request(session, "a"), Ct)).Value.Confirmation!.Token;
        Assert.Equal(SyncStatus.Applied, (await UseCases().ExecuteAsync(Request(session, "a", token), Ct)).Value.Status);
        Assert.Equal("CREATE TABLE a (id int)", Assert.Single(_connector.Commands).Text);
        Assert.Equal(("admin.table.create", AuditOutcome.Succeeded), (Assert.Single(_audit.Items).Operation, _audit.Items[0].Outcome));

        Assert.Equal(SyncStatus.ConfirmationRequired, (await UseCases().ExecuteAsync(Request(session, "a", token), Ct)).Value.Status);
        Assert.Single(_connector.Commands);
    }

    [Fact]
    public async Task AReadOnlyConnection_GetsNoToken_AndTheAttemptIsAudited()
    {
        var session = Open(readOnly: true, Create);

        Assert.Null((await UseCases().PreviewAsync(Request(session, "a"), Ct)).Value.Confirmation);
        var run = await UseCases().ExecuteAsync(Request(session, "a", "forged"), Ct);

        Assert.True(run.IsFailure);
        Assert.Empty(_connector.Commands);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task WhatTheDesignerDoesNotDraw_IsRefused()
    {
        var session = Open(capabilities: Create);
        var drop = new CreateTableRequest(session, new DropTableChange(Table("customers")), null);
        Assert.Equal("ddl.change_unsupported", (await UseCases().PreviewAsync(drop, Ct)).Error!.Code);
        Assert.Equal("ddl.change_unsupported", (await UseCases().ExecuteAsync(drop, Ct)).Error!.Code);

        _connector.OnSchemaScript = (_, _) => new SchemaScript([new SchemaScriptStatement("CREATE TABLE a (id int); DROP TABLE customers", "a", false)], []);
        Assert.Equal("sync.script_inconsistent", (await UseCases().PreviewAsync(Request(session, "a"), Ct)).Error!.Code);

        Assert.True((await UseCases().PreviewAsync(Request(Open(), "a"), Ct)).IsFailure);
        Assert.True((await UseCases().PreviewAsync(Request(Guid.NewGuid(), "a"), Ct)).IsFailure);
        Assert.Empty(_connector.Commands);
    }

    [Theory]
    [InlineData("runScript", "Ctrl+Shift+F5", true)]
    [InlineData("runScript", "", true)]
    [InlineData("run script", "F5", false)]
    [InlineData("runScript", "F5\n", false)]
    [InlineData("", "F5", false)]
    public async Task Shortcuts_KeepOnlyWhatIsValid(string id, string gesture, bool valid)
    {
        var shortcuts = new ShortcutUseCases(_preferences);

        Assert.Equal(valid, (await shortcuts.SaveAsync(new Dictionary<string, string> { [id] = gesture }, Ct)).IsSuccess);
        Assert.Equal(valid ? 1 : 0, (await shortcuts.GetAsync(Ct)).Value.Count);

        // A value damaged outside the application is ignored, not an error at start.
        await _preferences.SetAsync(ShortcutUseCases.Key, "{not json", Ct);
        Assert.Empty((await shortcuts.GetAsync(Ct)).Value);
    }
}
