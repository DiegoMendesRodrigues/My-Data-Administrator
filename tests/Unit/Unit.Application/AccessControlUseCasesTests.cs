using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Reading users, roles and grants (ADR-MDA-069).</summary>
public sealed class AccessControlUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AccessControlUseCasesTests()
    {
        _connector.AccessControl = new Commands();
        _connector.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(command.Text switch
        {
            "principals" => Set(
                ["name", "can_login", "superuser", "create_db", "create_role", "replication", "inherit", "connection_limit", "valid_until", "is_current", "is_system"],
                ["ana", 1, 0, 0, 0, 0, 1, -1, null, 1, 0],
                ["readers", 0, 0, 0, 0, 0, 1, -1, null, 0, 0]),
            "memberships" => Set(["role_name", "member_name", "admin_option"], ["readers", "ana", 0]),
            _ => Set(
                ["object_type", "schema_name", "object_name", "privilege", "grantable", "grantee"],
                ["table", "public", "t", "SELECT", 0, "readers"],
                ["table", "public", "t", "INSERT", 1, "ana"]),
        }));
    }

    private readonly InMemoryAuditRepository _audit = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
    private IServiceProvider? _security;

    private Guid Open(bool readOnly = true)
    {
        _sessions.Environment = EnvironmentKind.Test;
        return _sessions.Add(_connector, readOnly).Session.Descriptor.SessionId.Value;
    }

    private AccessControlUseCases UseCases()
    {
        _security ??= QueryUseCaseFactory.NewSecurity(_time);
        return new(
            _sessions, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
            new AuditRecorder(_audit, new AuditSettingsStore(new InMemoryPreferenceRepository()), new AuditInsertCounter(), _time,
                NullLogger<AuditRecorder>.Instance),
            new QueryExecutionLimits(), _time);
    }

    private static AccessChange[] Password(string value) =>
        [new(AccessChangeKind.SetPassword, "ana", Password: new NewPassword(value))];

    [Fact]
    public async Task GetPrincipal_SaysWhichGrantsAreDirect_AndTheRoles()
    {
        var details = (await UseCases().GetPrincipalAsync(Open(), "ana", null, Ct)).Value;

        Assert.True(details.Principal.CanLogin);
        Assert.Equal("readers", Assert.Single(details.MemberOf).Name);
        Assert.Empty(details.Members);
        Assert.Equal([false, true], details.Privileges.Select(p => p.Direct));
        Assert.False(details.Truncated);
    }

    [Fact]
    public async Task AnUnknownPrincipal_AndAConnectorWithoutAccess_AreReported()
    {
        var session = Open();
        Assert.Equal("access.not_found", (await UseCases().GetPrincipalAsync(session, "ANA", null, Ct)).Error!.Code);

        _connector.AccessControl = null;
        Assert.Equal("access.unsupported", (await UseCases().ListPrincipalsAsync(session, Ct)).Error!.Code);
    }

    [Fact]
    public async Task APassword_IsMaskedInThePreview_AndTheTokenOnlyServesThatPassword()
    {
        var session = Open(readOnly: false);
        var preview = (await UseCases().PreviewAsync(session, Password("first"), Ct)).Value;

        Assert.Equal(["set ana ********"], preview.Script);
        Assert.Contains(AccessWarningKind.Partial, preview.Warnings.Append(AccessWarningKind.Partial));
        var other = await UseCases().ApplyAsync(session, Password("second"), preview.Confirmation.Token, Ct);
        Assert.False(other.IsSuccess);
        Assert.DoesNotContain(_connector.Commands, c => c.Text.StartsWith("set ", StringComparison.Ordinal));

        preview = (await UseCases().PreviewAsync(session, Password("first"), Ct)).Value;
        var applied = (await UseCases().ApplyAsync(session, Password("first"), preview.Confirmation.Token, Ct)).Value;

        Assert.True(applied.Applied, applied.ErrorMessage);
        Assert.Contains(_connector.Commands, c => c.Text == "set ana first");
        var audit = Assert.Single(_audit.Items);
        Assert.DoesNotContain("first", audit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadOnly_BlocksAndAudits_AndRemovingFromOnesOwnRoleWarns()
    {
        var session = Open(readOnly: true);
        AccessChange[] changes = [new(AccessChangeKind.RevokeRole, "ana", Role: "readers")];

        var preview = (await UseCases().PreviewAsync(session, changes, Ct)).Value;
        var applied = await UseCases().ApplyAsync(session, changes, preview.Confirmation.Token, Ct);

        Assert.True(preview.Destructive);
        Assert.Contains(AccessWarningKind.OwnAccess, preview.Warnings);
        Assert.False(applied.IsSuccess);
        Assert.Single(_audit.Items);
    }

    private static QueryExecutionResult Set(string[] columns, params object?[][] rows) => new(
        [QueryResultSet.FromRows(columns.Select(c => new ColumnDefinition(c, "text", typeof(object), true)).ToArray(), rows)], null, TimeSpan.Zero, null);

    private sealed class Commands : IAccessControlProvider
    {
        public DatabaseCommand BuildPrincipalsCommand() => Read("principals");

        public DatabaseCommand BuildMembershipsCommand() => Read("memberships");

        public AccessFeatures Features { get; } = new([], new Dictionary<string, IReadOnlyList<string>>(), false, []);

        public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => Read("privileges");

        public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings) =>
            changes.Select(c => new AccessStep(
                $"set {c.Principal} {c.Password?.Value}", $"set {c.Principal} {(c.Password is null ? string.Empty : "********")}")).ToArray();

        private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
    }
}
