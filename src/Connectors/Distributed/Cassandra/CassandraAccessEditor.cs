using System.Text.RegularExpressions;
using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Roles and permissions of Cassandra (ADR-MDA-104). They need <c>PasswordAuthenticator</c> and <c>CassandraAuthorizer</c> on the
/// server; without them the server refuses. A managed service that manages roles elsewhere (Keyspaces) refuses them too.
/// </summary>
internal sealed partial class CassandraAccessEditor : DirectAccessControl<CassandraSession>
{
    private const string Global = "global";

    private const string Keyspace = "schema";

    private const string Table = "table";

    private static readonly IReadOnlyList<string> All = ["SELECT", "MODIFY", "CREATE", "ALTER", "DROP", "AUTHORIZE"];

    public override AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin), nameof(PrincipalOptions.Superuser)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            [Table] = ["SELECT", "MODIFY", "ALTER", "DROP", "AUTHORIZE"],
            [Keyspace] = All,
            [Global] = All,
        },
        TransactionalChanges: false, Scopes: [], AdminOption: false);

    [GeneratedRegex(@"^<(keyspace|table) ([^.>]+)(?:\.([^>]+))?>$")]
    private static partial Regex Resource();

    protected override Result<IReadOnlyList<AccessStep>> Plan(AccessChange change)
    {
        var name = CassandraWrites.Quote(change.Principal);
        var options = change.Options;
        var login = options?.CanLogin == true;
        var super = options?.Superuser == true ? "true" : "false";
        switch (change.Kind)
        {
            case AccessChangeKind.CreatePrincipal when login:
                return change.Password is { } password
                    ? Cql($"CREATE ROLE {name} WITH LOGIN = true AND SUPERUSER = {super} AND PASSWORD = ",
                        password.Value)
                    : PasswordRequired;
            case AccessChangeKind.CreatePrincipal:
                return Cql($"CREATE ROLE {name} WITH LOGIN = false AND SUPERUSER = {super}");
            case AccessChangeKind.AlterPrincipal when options is not null:
                return Cql($"ALTER ROLE {name} WITH LOGIN = {(login ? "true" : "false")} AND SUPERUSER = {super}");
            case AccessChangeKind.SetPassword when change.Password is { } renewed:
                return Cql($"ALTER ROLE {name} WITH PASSWORD = ", renewed.Value);
            case AccessChangeKind.DropPrincipal:
                return Cql($"DROP ROLE {name}");
            case AccessChangeKind.GrantRole when change.Role is { } role:
                return Cql($"GRANT {CassandraWrites.Quote(role)} TO {name}");
            case AccessChangeKind.RevokeRole when change.Role is { } taken:
                return Cql($"REVOKE {CassandraWrites.Quote(taken)} FROM {name}");
            case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                when change.ObjectType is { } type && change.Privilege is { } privilege
                && Features.Privileges.TryGetValue(type, out var allowed) && allowed.Contains(privilege):
                var on = type switch
                {
                    Global => "ALL KEYSPACES",
                    Keyspace when change.Object is { Length: > 0 } keyspace => "KEYSPACE " + CassandraWrites.Quote(keyspace),
                    Table when change is { Schema: { Length: > 0 } owner, Object: { Length: > 0 } table } =>
                        $"TABLE {CassandraWrites.Quote(owner)}.{CassandraWrites.Quote(table)}",
                    _ => null,
                };
                if (on is null)
                {
                    return Error.Validation("access.object_required", "Name the keyspace and, for a table, the table.");
                }

                return Cql(change.Kind == AccessChangeKind.GrantPrivilege
                    ? $"GRANT {privilege} ON {on} TO {name}"
                    : $"REVOKE {privilege} ON {on} FROM {name}");
            default:
                return Unsupported("Cassandra does not make this change.");
        }
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(
        CassandraSession session, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(session, "LIST ROLES", cancellationToken).ConfigureAwait(false);
        return rows.Take(MaxPrincipals).Select(r =>
        {
            var name = r.GetValue<string>("role");
            var login = r.GetValue<bool>("login");
            return Principal(name, !login, superuser: r.GetValue<bool>("super"), isCurrent: name == session.UserName);
        }).ToList();
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(
        CassandraSession session, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await QueryAsync(session, "SELECT role, member FROM system_auth.role_members", cancellationToken).ConfigureAwait(false);
            return rows.Select(r => Membership(r.GetValue<string>("role"), r.GetValue<string>("member"))).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedException or InvalidQueryException)
        {
            return Array.Empty<Dictionary<string, object?>>();
        }
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        CassandraSession session, string principal, CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        try
        {
            var found = await QueryAsync(session, "LIST ALL PERMISSIONS OF " + CassandraWrites.Quote(principal), cancellationToken).ConfigureAwait(false);
            foreach (var row in found)
            {
                var resource = row.GetValue<string>("resource");
                var (permission, grantee) = (row.GetValue<string>("permission"), row.GetValue<string>("role"));
                var match = Resource().Match(resource);
                rows.Add(resource == "<all keyspaces>" ? Grant(Global, null, "*", permission, grantee)
                    : !match.Success ? Grant("resource", null, resource, permission, grantee)
                    : match.Groups[1].Value == "keyspace" ? Grant(Keyspace, null, match.Groups[2].Value, permission, grantee)
                    : Grant(Table, match.Groups[2].Value, match.Groups[3].Value, permission, grantee));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedException or InvalidQueryException)
        {
            // A server without an authorizer has no permissions to list.
        }

        return rows;
    }

    protected override async Task<Result<Unit>> ApplyAsync(CassandraSession session, string?[] arguments, CancellationToken cancellationToken)
    {
        var statement = arguments[1] is { } password
            ? arguments[0] + "'" + password.Replace("'", "''", StringComparison.Ordinal) + "'"
            : arguments[0]!;
        var run = await CassandraWrites.WriteAsync(session, statement, [], cancellationToken).ConfigureAwait(false);
        return run.IsSuccess ? Unit.Value : run.Error!;
    }

    protected override Error Failure(Exception exception, bool cancelled) => CassandraErrors.From(exception, cancelled);

    // The password goes apart and is only joined to the statement when it runs.
    private static Result<IReadOnlyList<AccessStep>> Cql(string statement, string? password = null) =>
        One(password is null ? statement : statement + "'********'", statement, password);

    private static async Task<IEnumerable<Row>> QueryAsync(CassandraSession session, string statement, CancellationToken cancellationToken) =>
        await session.Driver.ExecuteAsync(new SimpleStatement(statement)).WaitAsync(cancellationToken).ConfigureAwait(false);
}
