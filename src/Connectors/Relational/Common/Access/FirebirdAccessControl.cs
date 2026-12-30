using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// Firebird 3+ users and roles (ADR-MDA-095). Users live in the security database, usually shared by the whole server; who is not
/// an administrator sees only their own line. New names are regular identifiers, written in capitals: the client sends them so.
/// </summary>
public sealed partial class FirebirdAccessControl : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> TablePrivileges = ["SELECT", "INSERT", "UPDATE", "DELETE", "REFERENCES"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["database"] = ["CREATE TABLE", "CREATE VIEW", "CREATE PROCEDURE", "CREATE FUNCTION", "CREATE SEQUENCE"],
            ["table"] = TablePrivileges,
            ["view"] = TablePrivileges,
        },
        TransactionalChanges: true,
        Scopes: [PrincipalScopes.User, PrincipalScopes.DatabaseRole]);

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read("""
        SELECT TRIM(u.SEC$USER_NAME) AS "name", CASE WHEN u.SEC$ACTIVE THEN 1 ELSE 0 END AS "can_login",
               CASE WHEN u.SEC$ADMIN OR u.SEC$USER_NAME = 'SYSDBA' THEN 1 ELSE 0 END AS "superuser", 0 AS "create_db", 0 AS "create_role",
               0 AS "replication", 1 AS "inherit", CAST(NULL AS INTEGER) AS "connection_limit", CAST(NULL AS VARCHAR(40)) AS "valid_until",
               CASE WHEN u.SEC$USER_NAME = CURRENT_USER THEN 1 ELSE 0 END AS "is_current",
               CASE WHEN u.SEC$USER_NAME = 'SYSDBA' THEN 1 ELSE 0 END AS "is_system", 0 AS "is_role", 'user' AS "scope"
        FROM SEC$USERS u
        UNION ALL
        SELECT TRIM(r.RDB$ROLE_NAME), 0, 0, 0, 0, 0, 1, NULL, NULL, 0,
               CASE WHEN COALESCE(r.RDB$SYSTEM_FLAG, 0) <> 0 THEN 1 ELSE 0 END, 1, 'database_role'
        FROM RDB$ROLES r
        ORDER BY 1
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => Read("""
        SELECT TRIM(p.RDB$RELATION_NAME) AS "role_name", TRIM(p.RDB$USER) AS "member_name",
               CASE WHEN COALESCE(p.RDB$GRANT_OPTION, 0) > 0 THEN 1 ELSE 0 END AS "admin_option", 'database_role' AS "scope"
        FROM RDB$USER_PRIVILEGES p WHERE p.RDB$PRIVILEGE = 'M' ORDER BY 1, 2
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => new(
        """
        SELECT CASE WHEN p.RDB$RELATION_NAME STARTING WITH 'SQL$' THEN 'database'
                    WHEN p.RDB$OBJECT_TYPE IN (0, 1) THEN CASE WHEN r.RDB$VIEW_BLR IS NULL THEN 'table' ELSE 'view' END
                    ELSE 'object' END AS "object_type",
               CAST(NULL AS VARCHAR(63)) AS "schema_name", TRIM(p.RDB$RELATION_NAME) AS "object_name",
               TRIM(CASE p.RDB$PRIVILEGE WHEN 'S' THEN 'SELECT' WHEN 'I' THEN 'INSERT' WHEN 'U' THEN 'UPDATE' WHEN 'D' THEN 'DELETE'
                    WHEN 'R' THEN 'REFERENCES' WHEN 'X' THEN 'EXECUTE' WHEN 'G' THEN 'USAGE' WHEN 'C' THEN 'CREATE' WHEN 'L' THEN 'ALTER'
                    WHEN 'O' THEN 'DROP' ELSE p.RDB$PRIVILEGE END) AS "privilege",
               CASE WHEN COALESCE(p.RDB$GRANT_OPTION, 0) > 0 THEN 1 ELSE 0 END AS "grantable", TRIM(p.RDB$USER) AS "grantee"
        FROM RDB$USER_PRIVILEGES p
        LEFT JOIN RDB$RELATIONS r ON r.RDB$RELATION_NAME = p.RDB$RELATION_NAME
        WHERE p.RDB$PRIVILEGE <> 'M' AND COALESCE(r.RDB$SYSTEM_FLAG, 0) = 0
              AND (p.RDB$USER = @principal OR p.RDB$USER = 'PUBLIC' OR p.RDB$USER IN (
                  SELECT m.RDB$RELATION_NAME FROM RDB$USER_PRIVILEGES m WHERE m.RDB$PRIVILEGE = 'M' AND m.RDB$USER = @principal))
        ORDER BY 1, 3, 4, 6
        ROWS 2001
        """,
        new Dictionary<string, object?> { ["principal"] = principal }, null, true);

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var created = changes.Where(c => c.Kind == AccessChangeKind.CreatePrincipal).Select(c => c.Principal).ToHashSet(StringComparer.Ordinal);
        string Name(string name) => Quote(created.Contains(name) ? name.ToUpperInvariant() : name);

        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            var name = change.Principal;
            if (!AccessScript.IsName(name) || name.ToUpperInvariant() is "SYSDBA" or "PUBLIC")
            {
                return AccessScript.Invalid("This user or role cannot be changed here.");
            }

            var who = Name(name);
            var isUser = change.Scope != PrincipalScopes.DatabaseRole;
            var to = (isUser ? "USER " : "ROLE ") + who;
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal when !Regular().IsMatch(name):
                    return AccessScript.Invalid("A new name starts with a letter and has only letters, digits, _ and $ (63 at most).");

                case AccessChangeKind.CreatePrincipal when !isUser:
                    steps.Add(new AccessStep($"CREATE ROLE {who}"));
                    break;

                case AccessChangeKind.CreatePrincipal when change.Options is { } options && AccessScript.IsPassword(change.Password):
                    var state = options.CanLogin ? string.Empty : " INACTIVE";
                    steps.Add(new AccessStep(
                        $"CREATE USER {who} PASSWORD {Literal(change.Password!.Value)}{state}", $"CREATE USER {who} PASSWORD '********'{state}"));
                    break;

                case AccessChangeKind.AlterPrincipal when isUser && change.Options is { } options:
                    steps.Add(new AccessStep($"ALTER USER {who} {(options.CanLogin ? "ACTIVE" : "INACTIVE")}"));
                    break;

                case AccessChangeKind.SetPassword when isUser && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"ALTER USER {who} PASSWORD {Literal(change.Password!.Value)}", $"ALTER USER {who} PASSWORD '********'"));
                    break;

                case AccessChangeKind.DropPrincipal:
                    steps.Add(new AccessStep($"DROP {(isUser ? "USER" : "ROLE")} {who}"));
                    break;

                case AccessChangeKind.GrantRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"GRANT {Name(change.Role!)} TO {to}{(change.WithOption ? " WITH ADMIN OPTION" : string.Empty)}"));
                    break;

                case AccessChangeKind.RevokeRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"REVOKE {Name(change.Role!)} FROM {to}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    steps.Add(new AccessStep(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege}{on} TO {to}{(change.WithOption ? " WITH GRANT OPTION" : string.Empty)}"
                        : $"REVOKE {change.Privilege}{on} FROM {to}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete (a new user needs a password) or not offered for Firebird.");
            }
        }

        return steps;
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string Literal(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string? On(AccessChange change) => change.ObjectType switch
    {
        "database" => string.Empty,
        _ when !AccessScript.IsName(change.Object) => null,
        _ => $" ON TABLE {Quote(change.Object!)}",
    };

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_$]{0,62}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Regular();
}
