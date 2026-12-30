using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// SingleStore users and privileges (ADR-MDA-095). Roles reach a user through groups there, so they are not offered. Written from
/// the documentation and never run against a server: the privilege views follow MySQL and were not confirmed.
/// </summary>
public sealed class SingleStoreAccessControl : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> TablePrivileges =
        ["SELECT", "INSERT", "UPDATE", "DELETE", "CREATE", "DROP", "INDEX", "ALTER"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        [],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["global"] = ["SELECT", "INSERT", "UPDATE", "DELETE", "CREATE", "DROP", "PROCESS", "RELOAD", "CREATE USER", "SHOW METADATA"],
            ["database"] = [.. TablePrivileges, "EXECUTE", "CREATE VIEW", "SHOW VIEW", "LOCK TABLES", "CREATE TEMPORARY TABLES"],
            ["table"] = TablePrivileges,
            ["view"] = TablePrivileges,
        },
        TransactionalChanges: false,
        Scopes: [],
        HostQualifiedNames: true,
        AdminOption: false);

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read("""
        SELECT CONCAT(USER, '@', HOST) AS name, 1 AS can_login, 0 AS superuser, 0 AS create_db, 0 AS create_role, 0 AS `replication`,
               1 AS `inherit`, NULL AS connection_limit, NULL AS valid_until,
               IF(CONCAT(USER, '@', HOST) = CURRENT_USER(), 1, 0) AS is_current, 0 AS is_system, 0 AS is_role
        FROM information_schema.USERS ORDER BY USER, HOST
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() =>
        Read("SELECT '' AS role_name, '' AS member_name, 0 AS admin_option FROM information_schema.USERS WHERE 1 = 0");

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var at = principal.LastIndexOf('@');
        var (user, host) = at < 0 ? (principal, "%") : (principal[..at], principal[(at + 1)..]);
        return new DatabaseCommand(
            """
            SELECT p.object_type, p.schema_name, p.object_name, p.privilege, p.grantable,
                   TRIM(TRAILING '@' FROM REPLACE(p.grantee, '''', '')) AS grantee
            FROM (
                SELECT 'global' AS object_type, NULL AS schema_name, '*' AS object_name, PRIVILEGE_TYPE AS privilege,
                       IF(IS_GRANTABLE = 'YES', 1, 0) AS grantable, GRANTEE AS grantee
                FROM information_schema.USER_PRIVILEGES WHERE PRIVILEGE_TYPE <> 'USAGE'
                UNION ALL
                SELECT 'database', NULL, TABLE_SCHEMA, PRIVILEGE_TYPE, IF(IS_GRANTABLE = 'YES', 1, 0), GRANTEE
                FROM information_schema.SCHEMA_PRIVILEGES
                UNION ALL
                SELECT 'table', TABLE_SCHEMA, TABLE_NAME, PRIVILEGE_TYPE, IF(IS_GRANTABLE = 'YES', 1, 0), GRANTEE
                FROM information_schema.TABLE_PRIVILEGES
            ) p
            WHERE p.grantee = @grantee
            ORDER BY 1, 2, 3, 4
            LIMIT 2001
            """,
            new Dictionary<string, object?> { ["grantee"] = $"'{user}'@'{host}'" }, null, true);
    }

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            var name = change.Principal;
            if (!AccessScript.IsName(name) || !name.Contains('@', StringComparison.Ordinal))
            {
                return AccessScript.Invalid("A SingleStore user is written as user@host.");
            }

            var who = MySqlText.Account(name, backslash: true);
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal when AccessScript.IsPassword(change.Password):
                    steps.Add(Step(
                        $"CREATE USER {who} IDENTIFIED BY {MySqlText.Literal(change.Password!.Value, backslash: true)}",
                        $"CREATE USER {who} IDENTIFIED BY '********'"));
                    break;

                case AccessChangeKind.SetPassword when AccessScript.IsPassword(change.Password):
                    steps.Add(Step(
                        $"SET PASSWORD FOR {who} = PASSWORD({MySqlText.Literal(change.Password!.Value, backslash: true)})",
                        $"SET PASSWORD FOR {who} = PASSWORD('********')"));
                    break;

                case AccessChangeKind.DropPrincipal:
                    steps.Add(Step($"DROP USER {who}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    steps.Add(Step(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege} ON {on} TO {who}{(change.WithOption ? " WITH GRANT OPTION" : string.Empty)}"
                        : $"REVOKE {change.Privilege} ON {on} FROM {who}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete or not offered for SingleStore (roles reach users through groups).");
            }
        }

        return steps;
    }

    private static AccessStep Step(string text, string? masked = null) => new(text, masked ?? text, transactional: false);

    private static string Quote(string name) => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`";

    private static string? On(AccessChange change) => change.ObjectType switch
    {
        "global" => "*.*",
        _ when !AccessScript.IsName(change.Object) => null,
        "database" => $"{Quote(change.Object!)}.*",
        _ when !AccessScript.IsName(change.Schema) => null,
        _ => $"{Quote(change.Schema!)}.{Quote(change.Object!)}",
    };

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
}
