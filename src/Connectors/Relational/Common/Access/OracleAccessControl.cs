using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// Oracle users and roles (ADR-MDA-095). Reading needs <c>SELECT_CATALOG_ROLE</c>. Every command commits on its own, so a failure
/// may leave the change partial. A new name is written in capitals, as the server writes a name that is not quoted.
/// </summary>
public sealed partial class OracleAccessControl : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> TablePrivileges = ["SELECT", "INSERT", "UPDATE", "DELETE", "REFERENCES", "ALTER", "INDEX", "READ"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["database"] = ["CREATE SESSION", "CREATE TABLE", "CREATE VIEW", "CREATE SEQUENCE", "CREATE PROCEDURE", "CREATE TRIGGER"],
            ["table"] = TablePrivileges,
            ["view"] = ["SELECT", "INSERT", "UPDATE", "DELETE", "READ"],
            ["sequence"] = ["SELECT", "ALTER"],
        },
        TransactionalChanges: false,
        Scopes: [PrincipalScopes.User, PrincipalScopes.DatabaseRole]);

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read("""
        SELECT u.username AS "name", CASE WHEN u.account_status LIKE '%LOCKED%' THEN 0 ELSE 1 END AS "can_login",
               CASE WHEN EXISTS (SELECT 1 FROM dba_role_privs r WHERE r.grantee = u.username AND r.granted_role = 'DBA') THEN 1 ELSE 0 END AS "superuser",
               0 AS "create_db", 0 AS "create_role", 0 AS "replication", 1 AS "inherit", NULL AS "connection_limit",
               TO_CHAR(u.expiry_date, 'YYYY-MM-DD') AS "valid_until", CASE WHEN u.username = USER THEN 1 ELSE 0 END AS "is_current",
               CASE WHEN u.oracle_maintained = 'Y' OR u.common = 'YES' THEN 1 ELSE 0 END AS "is_system", 0 AS "is_role", 'user' AS "scope"
        FROM dba_users u
        UNION ALL
        SELECT r.role, 0, 0, 0, 0, 0, 1, NULL, NULL, 0,
               CASE WHEN r.oracle_maintained = 'Y' OR r.common = 'YES' THEN 1 ELSE 0 END, 1, 'database_role'
        FROM dba_roles r
        ORDER BY 1
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => Read("""
        SELECT granted_role AS "role_name", grantee AS "member_name", CASE admin_option WHEN 'YES' THEN 1 ELSE 0 END AS "admin_option",
               'database_role' AS "scope"
        FROM dba_role_privs ORDER BY 1, 2
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => new(
        """
        SELECT * FROM (
            SELECT LOWER(p.type) AS "object_type", p.owner AS "schema_name", p.table_name AS "object_name", p.privilege AS "privilege",
                   CASE p.grantable WHEN 'YES' THEN 1 ELSE 0 END AS "grantable", p.grantee AS "grantee"
            FROM dba_tab_privs p
            WHERE p.grantee <> 'PUBLIC' OR p.owner IN (SELECT username FROM dba_users WHERE oracle_maintained = 'N')
            UNION ALL
            SELECT 'database', NULL, NULL, s.privilege, CASE s.admin_option WHEN 'YES' THEN 1 ELSE 0 END, s.grantee
            FROM dba_sys_privs s
        )
        WHERE "grantee" IN (:principal, 'PUBLIC') OR "grantee" IN (
            SELECT granted_role FROM dba_role_privs START WITH grantee = :principal CONNECT BY PRIOR granted_role = grantee)
        ORDER BY 1, 2, 3, 4, 6
        FETCH FIRST 2001 ROWS ONLY
        """,
        new Dictionary<string, object?> { ["principal"] = principal }, null, true);

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);

        // What is created here is written in capitals, and so is what the same set of changes does to it.
        var created = changes.Where(c => c.Kind == AccessChangeKind.CreatePrincipal).Select(c => c.Principal).ToHashSet(StringComparer.Ordinal);
        string Name(string name) => Quote(created.Contains(name) ? name.ToUpperInvariant() : name);

        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            var name = change.Principal;
            if (!AccessScript.IsName(name) || name.Contains('"', StringComparison.Ordinal) || name.StartsWith("C##", StringComparison.OrdinalIgnoreCase)
                || name.ToUpperInvariant() is "SYS" or "SYSTEM" or "PUBLIC")
            {
                return AccessScript.Invalid("This user or role cannot be changed here.");
            }

            var who = Name(name);
            var isUser = change.Scope != PrincipalScopes.DatabaseRole;
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal when !Regular().IsMatch(name):
                    return AccessScript.Invalid("A new name starts with a letter and has only letters, digits, _, $ and #.");

                case AccessChangeKind.CreatePrincipal when !isUser:
                    steps.Add(Step($"CREATE ROLE {who}"));
                    break;

                case AccessChangeKind.CreatePrincipal when change.Options is { } options && IsPassword(change.Password):
                    steps.Add(Step($"CREATE USER {who} IDENTIFIED BY \"{change.Password!.Value}\"", $"CREATE USER {who} IDENTIFIED BY \"********\""));
                    steps.Add(Step(options.CanLogin ? $"GRANT CREATE SESSION TO {who}" : $"ALTER USER {who} ACCOUNT LOCK"));
                    break;

                case AccessChangeKind.AlterPrincipal when isUser && change.Options is { } options:
                    steps.Add(Step($"ALTER USER {who} ACCOUNT {(options.CanLogin ? "UNLOCK" : "LOCK")}"));
                    break;

                case AccessChangeKind.SetPassword when isUser && IsPassword(change.Password):
                    steps.Add(Step($"ALTER USER {who} IDENTIFIED BY \"{change.Password!.Value}\"", $"ALTER USER {who} IDENTIFIED BY \"********\""));
                    break;

                case AccessChangeKind.DropPrincipal:
                    steps.Add(Step($"DROP {(isUser ? "USER" : "ROLE")} {who}"));
                    break;

                case AccessChangeKind.GrantRole when AccessScript.IsName(change.Role) && !change.Role!.Contains('"', StringComparison.Ordinal):
                    steps.Add(Step($"GRANT {Name(change.Role)} TO {who}{(change.WithOption ? " WITH ADMIN OPTION" : string.Empty)}"));
                    break;

                case AccessChangeKind.RevokeRole when AccessScript.IsName(change.Role) && !change.Role!.Contains('"', StringComparison.Ordinal):
                    steps.Add(Step($"REVOKE {Name(change.Role)} FROM {who}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    var option = !change.WithOption ? string.Empty : change.ObjectType == "database" ? " WITH ADMIN OPTION" : " WITH GRANT OPTION";
                    steps.Add(Step(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege}{on} TO {who}{option}"
                        : $"REVOKE {change.Privilege}{on} FROM {who}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete (a new user needs a password without quotes) or not offered for Oracle.");
            }
        }

        return steps;
    }

    private static AccessStep Step(string text, string? masked = null) => new(text, masked ?? text, transactional: false);

    // The password goes between double quotes, so it cannot hold one.
    private static bool IsPassword(NewPassword? password) => AccessScript.IsPassword(password) && !password!.Value.Contains('"', StringComparison.Ordinal);

    private static string Quote(string name) => "\"" + name + "\"";

    private static string? On(AccessChange change) => change.ObjectType switch
    {
        "database" => string.Empty,
        _ when !AccessScript.IsName(change.Object) || !AccessScript.IsName(change.Schema) => null,
        _ when change.Object!.Contains('"', StringComparison.Ordinal) || change.Schema!.Contains('"', StringComparison.Ordinal) => null,
        _ => $" ON {Quote(change.Schema!)}.{Quote(change.Object!)}",
    };

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_$#]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Regular();
}
