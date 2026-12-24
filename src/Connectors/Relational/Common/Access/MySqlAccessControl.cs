using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// MySQL 8 and MariaDB 10.4+ (ADR-MDA-069). A user is <c>user@host</c>; a MariaDB role has no host. Reading needs
/// <c>SELECT</c> on the <c>mysql</c> database. Grants commit on their own, so a failure may leave the change partial.
/// </summary>
public sealed class MySqlAccessControl(bool mariaDb) : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> TablePrivileges =
        ["SELECT", "INSERT", "UPDATE", "DELETE", "CREATE", "DROP", "REFERENCES", "INDEX", "ALTER", "CREATE VIEW", "SHOW VIEW", "TRIGGER"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin), nameof(PrincipalOptions.ConnectionLimit)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["global"] = ["SELECT", "INSERT", "UPDATE", "DELETE", "CREATE", "DROP", "PROCESS", "RELOAD", "CREATE USER", "SHOW DATABASES"],
            ["database"] = [.. TablePrivileges, "EXECUTE", "CREATE ROUTINE", "ALTER ROUTINE", "EVENT", "LOCK TABLES", "CREATE TEMPORARY TABLES"],
            ["table"] = TablePrivileges,
            ["view"] = TablePrivileges,
        },
        TransactionalChanges: false,
        Scopes: []);

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read(mariaDb
        ? """
          SELECT IF(u.is_role = 'Y', u.User, CONCAT(u.User, '@', u.Host)) AS name,
                 IF(u.is_role = 'Y' OR JSON_VALUE(g.Priv, '$.account_locked') IN ('1', 'true'), 0, 1) AS can_login,
                 IF(u.Super_priv = 'Y', 1, 0) AS superuser, IF(u.Create_priv = 'Y', 1, 0) AS create_db,
                 IF(u.Create_user_priv = 'Y', 1, 0) AS create_role, IF(u.Repl_slave_priv = 'Y', 1, 0) AS `replication`, 1 AS `inherit`,
                 u.max_user_connections AS connection_limit, NULL AS valid_until,
                 IF(CONCAT(u.User, '@', u.Host) = CURRENT_USER(), 1, 0) AS is_current,
                 IF(u.User IN ('mariadb.sys', 'mysql'), 1, 0) AS is_system, IF(u.is_role = 'Y', 1, 0) AS is_role
          FROM mysql.user u LEFT JOIN mysql.global_priv g ON g.User = u.User AND g.Host = u.Host
          ORDER BY u.User, u.Host
          """
        : """
          SELECT CONCAT(User, '@', Host) AS name, IF(account_locked = 'Y', 0, 1) AS can_login,
                 IF(Super_priv = 'Y', 1, 0) AS superuser, IF(Create_priv = 'Y', 1, 0) AS create_db,
                 IF(Create_user_priv = 'Y', 1, 0) AS create_role, IF(Repl_slave_priv = 'Y', 1, 0) AS `replication`, 1 AS `inherit`,
                 max_user_connections AS connection_limit, NULL AS valid_until,
                 IF(CONCAT(User, '@', Host) = CURRENT_USER(), 1, 0) AS is_current,
                 IF(User LIKE 'mysql.%', 1, 0) AS is_system,
                 IF(account_locked = 'Y' AND password_expired = 'Y' AND authentication_string = '', 1, 0) AS is_role
          FROM mysql.user ORDER BY User, Host
          """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => Read(mariaDb
        ? """
          SELECT Role AS role_name, IF(Host = '', User, CONCAT(User, '@', Host)) AS member_name,
                 IF(Admin_option = 'Y', 1, 0) AS admin_option
          FROM mysql.roles_mapping ORDER BY 1, 2
          """
        : """
          SELECT CONCAT(FROM_USER, '@', FROM_HOST) AS role_name, CONCAT(TO_USER, '@', TO_HOST) AS member_name,
                 IF(WITH_ADMIN_OPTION = 'Y', 1, 0) AS admin_option
          FROM mysql.role_edges ORDER BY 1, 2
          """);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var at = principal.LastIndexOf('@');
        var (user, host) = at < 0 ? (principal, string.Empty) : (principal[..at], principal[(at + 1)..]);

        // information_schema writes the grantee as 'user'@'host'; the roles are followed from the mapping tables.
        var next = mariaDb
            ? """SELECT CONCAT('''', m.Role, '''@''''') FROM mysql.roles_mapping m JOIN g ON CONCAT('''', m.User, '''@''', m.Host, '''') = g.n"""
            : """SELECT CONCAT('''', e.FROM_USER, '''@''', e.FROM_HOST, '''') FROM mysql.role_edges e JOIN g ON CONCAT('''', e.TO_USER, '''@''', e.TO_HOST, '''') = g.n""";
        return new DatabaseCommand(
            $"""
            WITH RECURSIVE g(n) AS (
                SELECT CAST(@grantee AS CHAR(400))
                UNION
                {next}
            )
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
                UNION ALL
                SELECT 'column', TABLE_SCHEMA, CONCAT(TABLE_NAME, '.', COLUMN_NAME), PRIVILEGE_TYPE, IF(IS_GRANTABLE = 'YES', 1, 0), GRANTEE
                FROM information_schema.COLUMN_PRIVILEGES
            ) p
            WHERE p.grantee IN (SELECT n FROM g)
            ORDER BY 1, 2, 3, 4, 6
            LIMIT 2001
            """,
            new Dictionary<string, object?> { ["grantee"] = $"'{user}'@'{host}'" }, null, true);
    }

    /// <inheritdoc />
    public DatabaseCommand? BuildSettingsCommand() => Read("SELECT @@SESSION.sql_mode");

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var backslash = settings?.Contains("NO_BACKSLASH_ESCAPES", StringComparison.OrdinalIgnoreCase) != true;
        string Literal(string text) =>
            "'" + (backslash ? text.Replace("\\", "\\\\", StringComparison.Ordinal) : text).Replace("'", "''", StringComparison.Ordinal) + "'";
        string Account(string name)
        {
            var at = name.LastIndexOf('@');
            return at < 0 ? Literal(name) : Literal(name[..at]) + "@" + Literal(name[(at + 1)..]);
        }

        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            var name = change.Principal;
            if (!AccessScript.IsName(name) || name.StartsWith("mysql.", StringComparison.Ordinal) || name.StartsWith("mariadb.sys", StringComparison.Ordinal))
            {
                return AccessScript.Invalid("This user or role cannot be changed here.");
            }

            var who = Account(name);
            var isUser = name.Contains('@', StringComparison.Ordinal);
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal when change.Options is { CanLogin: false, ConnectionLimit: null } && change.Password is null:
                    steps.Add(new AccessStep($"CREATE ROLE {who}"));
                    break;

                case AccessChangeKind.CreatePrincipal when change.Options is { } options:
                    if (!isUser || !AccessScript.IsPassword(change.Password))
                    {
                        return AccessScript.Invalid("A new user is written as user@host and needs a password.");
                    }

                    var suffix = Limits(options);
                    steps.Add(new AccessStep(
                        $"CREATE USER {who} IDENTIFIED BY {Literal(change.Password!.Value)}{suffix}", $"CREATE USER {who} IDENTIFIED BY '********'{suffix}"));
                    break;

                case AccessChangeKind.AlterPrincipal when isUser && change.Options is { } options:
                    steps.Add(new AccessStep($"ALTER USER {who}{Limits(options, always: true)}"));
                    break;

                case AccessChangeKind.SetPassword when isUser && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"ALTER USER {who} IDENTIFIED BY {Literal(change.Password!.Value)}", $"ALTER USER {who} IDENTIFIED BY '********'"));
                    break;

                case AccessChangeKind.DropPrincipal:
                    steps.Add(new AccessStep($"DROP {(mariaDb && !isUser ? "ROLE" : "USER")} {who}"));
                    break;

                case AccessChangeKind.GrantRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"GRANT {Account(change.Role!)} TO {who}{(change.WithOption ? " WITH ADMIN OPTION" : string.Empty)}"));
                    break;

                case AccessChangeKind.RevokeRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"REVOKE {Account(change.Role!)} FROM {who}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    steps.Add(new AccessStep(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege} ON {on} TO {who}{(change.WithOption ? " WITH GRANT OPTION" : string.Empty)}"
                        : $"REVOKE {change.Privilege} ON {on} FROM {who}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete or not offered for this server.");
            }
        }

        return steps;
    }

    private static string Limits(PrincipalOptions options, bool always = false)
    {
        var text = new StringBuilder();
        if (options.ConnectionLimit is > 0 || always)
        {
            // 0 takes the limit of the server.
            text.Append(" WITH MAX_USER_CONNECTIONS ").Append(Math.Clamp(options.ConnectionLimit ?? 0, 0, 100_000).ToString(CultureInfo.InvariantCulture));
        }

        if (!options.CanLogin)
        {
            text.Append(" ACCOUNT LOCK");
        }
        else if (always)
        {
            text.Append(" ACCOUNT UNLOCK");
        }

        return text.ToString();
    }

    private static string Quote(string name) => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`";

    // In a database grant "_" and "%" are wildcards: escaped, unless the name came from the server already escaped.
    private static string Database(string name)
    {
        var text = new StringBuilder("`");
        for (var i = 0; i < name.Length; i++)
        {
            if (name[i] is '_' or '%' && (i == 0 || name[i - 1] != '\\'))
            {
                text.Append('\\');
            }

            text.Append(name[i]);
            if (name[i] == '`')
            {
                text.Append('`');
            }
        }

        return text.Append('`').ToString();
    }

    private static string? On(AccessChange change) => change.ObjectType switch
    {
        "global" => "*.*",
        _ when !AccessScript.IsName(change.Object) => null,
        "database" => $"{Database(change.Object!)}.*",
        _ when !AccessScript.IsName(change.Schema) => null,
        _ => $"{Quote(change.Schema!)}.{Quote(change.Object!)}",
    };

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
}
