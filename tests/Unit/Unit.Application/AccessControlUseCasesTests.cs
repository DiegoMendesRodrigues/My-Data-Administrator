using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Access;
using MyDataAdministrator.BuildingBlocks;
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

    private Guid Open() => _sessions.Add(_connector, readOnly: true).Session.Descriptor.SessionId.Value;

    private AccessControlUseCases UseCases() => new(_sessions, TimeProvider.System);

    [Fact]
    public async Task GetPrincipal_SaysWhichGrantsAreDirect_AndTheRoles()
    {
        var details = (await UseCases().GetPrincipalAsync(Open(), "ana", Ct)).Value;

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
        Assert.Equal("access.not_found", (await UseCases().GetPrincipalAsync(session, "ANA", Ct)).Error!.Code);

        _connector.AccessControl = null;
        Assert.Equal("access.unsupported", (await UseCases().ListPrincipalsAsync(session, Ct)).Error!.Code);
    }

    private static QueryExecutionResult Set(string[] columns, params object?[][] rows) => new(
        [QueryResultSet.FromRows(columns.Select(c => new ColumnDefinition(c, "text", typeof(object), true)).ToArray(), rows)], null, TimeSpan.Zero, null);

    private sealed class Commands : IAccessControlProvider
    {
        public DatabaseCommand BuildPrincipalsCommand() => Read("principals");

        public DatabaseCommand BuildMembershipsCommand() => Read("memberships");

        public DatabaseCommand BuildPrivilegesCommand(string principal) => Read("privileges");

        private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
    }
}
