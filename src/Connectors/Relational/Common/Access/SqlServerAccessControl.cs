using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// SQL Server (ADR-MDA-069): logins and server roles of the instance, users and roles of the database of the connection. The
/// password hashes are never read. Server permissions are shown and not edited. With <paramref name="contained"/> (Azure SQL
/// Database) there are only the users and roles of the database, and a user has its own password (ADR-MDA-095).
/// </summary>
public sealed class SqlServerAccessControl(bool contained = false) : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> ObjectPrivileges =
        ["SELECT", "INSERT", "UPDATE", "DELETE", "REFERENCES", "ALTER", "CONTROL", "VIEW DEFINITION"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        contained ? [] : [nameof(PrincipalOptions.CanLogin), nameof(PrincipalOptions.Login)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["database"] = ["CONNECT", "CREATE TABLE", "CREATE VIEW", "CREATE PROCEDURE", "SELECT", "INSERT", "UPDATE", "DELETE", "EXECUTE"],
            ["schema"] = ["SELECT", "INSERT", "UPDATE", "DELETE", "EXECUTE", "ALTER", "CONTROL", "REFERENCES", "VIEW DEFINITION"],
            ["table"] = ObjectPrivileges,
            ["view"] = ObjectPrivileges,
        },
        TransactionalChanges: true,
        Scopes: contained
            ? [PrincipalScopes.User, PrincipalScopes.DatabaseRole]
            : [PrincipalScopes.Login, PrincipalScopes.ServerRole, PrincipalScopes.User, PrincipalScopes.DatabaseRole],
        AdminOption: false);

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => contained ? ContainedPrincipals : Read("""
        SELECT p.name COLLATE DATABASE_DEFAULT AS name,
               CASE WHEN p.type = 'R' OR p.is_disabled = 1 THEN 0 ELSE 1 END AS can_login,
               ISNULL(IS_SRVROLEMEMBER('sysadmin', p.name), 0) AS superuser, 0 AS create_db, 0 AS create_role, 0 AS [replication],
               1 AS inherit, NULL AS connection_limit, NULL AS valid_until,
               CASE WHEN p.name = SUSER_SNAME() THEN 1 ELSE 0 END AS is_current,
               CASE WHEN p.name LIKE '##%' OR p.name LIKE 'NT %\%' OR p.name = 'public' OR p.is_fixed_role = 1 THEN 1 ELSE 0 END AS is_system,
               CASE WHEN p.type = 'R' THEN 1 ELSE 0 END AS is_role,
               CASE WHEN p.type = 'R' THEN 'server_role' ELSE 'login' END AS scope
        FROM sys.server_principals p WHERE p.type IN ('S', 'U', 'G', 'R')
        UNION ALL
        SELECT d.name COLLATE DATABASE_DEFAULT,
               CASE WHEN d.type = 'R' THEN 0 ELSE 1 END, 0, 0, 0, 0, 1, NULL, NULL,
               CASE WHEN d.name = USER_NAME() THEN 1 ELSE 0 END,
               CASE WHEN d.is_fixed_role = 1 OR d.name IN ('dbo', 'guest', 'sys', 'INFORMATION_SCHEMA', 'public') THEN 1 ELSE 0 END,
               CASE WHEN d.type = 'R' THEN 1 ELSE 0 END,
               CASE WHEN d.type = 'R' THEN 'database_role' ELSE 'user' END
        FROM sys.database_principals d WHERE d.type IN ('S', 'U', 'G', 'R', 'E', 'X')
        ORDER BY name
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => contained ? Read("""
        SELECT r.name AS role_name, m.name AS member_name, 0 AS admin_option, 'database_role' AS scope
        FROM sys.database_role_members x
        JOIN sys.database_principals r ON r.principal_id = x.role_principal_id
        JOIN sys.database_principals m ON m.principal_id = x.member_principal_id
        ORDER BY 1, 2
        """) : Read("""
        SELECT r.name COLLATE DATABASE_DEFAULT AS role_name, m.name COLLATE DATABASE_DEFAULT AS member_name,
               0 AS admin_option, 'server_role' AS scope
        FROM sys.server_role_members x
        JOIN sys.server_principals r ON r.principal_id = x.role_principal_id
        JOIN sys.server_principals m ON m.principal_id = x.member_principal_id
        UNION ALL
        SELECT r.name COLLATE DATABASE_DEFAULT, m.name COLLATE DATABASE_DEFAULT, 0, 'database_role'
        FROM sys.database_role_members x
        JOIN sys.database_principals r ON r.principal_id = x.role_principal_id
        JOIN sys.database_principals m ON m.principal_id = x.member_principal_id
        ORDER BY 1, 2
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => new(
        scope is PrincipalScopes.Login or PrincipalScopes.ServerRole
            ? """
              WITH roles(id) AS (
                  SELECT principal_id FROM sys.server_principals WHERE name = @principal
                  UNION ALL
                  SELECT m.role_principal_id FROM sys.server_role_members m JOIN roles ON m.member_principal_id = roles.id
              )
              SELECT TOP (2001) 'server' AS object_type, CAST(NULL AS sysname) AS schema_name, CAST(@@SERVERNAME AS sysname) AS object_name,
                     CASE WHEN p.state = 'D' THEN 'DENY ' ELSE '' END + p.permission_name AS privilege,
                     CASE WHEN p.state = 'W' THEN 1 ELSE 0 END AS grantable, SUSER_NAME(p.grantee_principal_id) AS grantee
              FROM sys.server_permissions p
              WHERE p.grantee_principal_id IN (SELECT id FROM roles) OR p.grantee_principal_id = SUSER_ID('public')
              ORDER BY 1, 4, 6
              """
            : """
              WITH roles(id) AS (
                  SELECT principal_id FROM sys.database_principals WHERE name = @principal
                  UNION ALL
                  SELECT m.role_principal_id FROM sys.database_role_members m JOIN roles ON m.member_principal_id = roles.id
              )
              SELECT TOP (2001)
                     CASE p.class WHEN 0 THEN 'database' WHEN 3 THEN 'schema'
                          ELSE CASE WHEN p.minor_id > 0 THEN 'column' WHEN o.type = 'V' THEN 'view' WHEN o.type = 'U' THEN 'table' ELSE 'object' END
                     END AS object_type,
                     CASE WHEN p.class = 1 THEN SCHEMA_NAME(o.schema_id) END AS schema_name,
                     CASE p.class WHEN 0 THEN DB_NAME() WHEN 3 THEN SCHEMA_NAME(p.major_id)
                          ELSE o.name + ISNULL('.' + c.name, '') END AS object_name,
                     CASE WHEN p.state = 'D' THEN 'DENY ' ELSE '' END + p.permission_name COLLATE DATABASE_DEFAULT AS privilege,
                     CASE WHEN p.state = 'W' THEN 1 ELSE 0 END AS grantable, USER_NAME(p.grantee_principal_id) AS grantee
              FROM sys.database_permissions p
              LEFT JOIN sys.objects o ON p.class = 1 AND o.object_id = p.major_id
              LEFT JOIN sys.columns c ON p.class = 1 AND c.object_id = p.major_id AND c.column_id = p.minor_id
              WHERE p.class IN (0, 1, 3) AND (p.class <> 1 OR o.is_ms_shipped = 0)
                    AND (p.grantee_principal_id IN (SELECT id FROM roles) OR p.grantee_principal_id = DATABASE_PRINCIPAL_ID('public'))
              ORDER BY 1, 2, 3, 4, 6
              """,
        new Dictionary<string, object?> { ["principal"] = principal }, null, true);

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            if (!AccessScript.IsName(change.Principal) || change.Principal.ToUpperInvariant() is "SA" or "DBO" or "GUEST" or "PUBLIC" or "SYS")
            {
                return AccessScript.Invalid("This user or role cannot be changed here.");
            }

            if (contained && change.Scope is PrincipalScopes.Login or PrincipalScopes.ServerRole)
            {
                return AccessScript.Invalid("Azure SQL Database has no logins or server roles to manage here.");
            }

            var who = Quote(change.Principal);
            var server = change.Scope is PrincipalScopes.Login or PrincipalScopes.ServerRole;
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal when change.Scope == PrincipalScopes.Login && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"CREATE LOGIN {who} WITH PASSWORD = {Literal(change.Password!.Value)}", $"CREATE LOGIN {who} WITH PASSWORD = '********'"));
                    if (change.Options is { CanLogin: false })
                    {
                        steps.Add(new AccessStep($"ALTER LOGIN {who} DISABLE"));
                    }

                    break;

                case AccessChangeKind.CreatePrincipal when change.Scope == PrincipalScopes.ServerRole:
                    steps.Add(new AccessStep($"CREATE SERVER ROLE {who}"));
                    break;

                case AccessChangeKind.CreatePrincipal when contained && change.Scope == PrincipalScopes.User && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"CREATE USER {who} WITH PASSWORD = {Literal(change.Password!.Value)}", $"CREATE USER {who} WITH PASSWORD = '********'"));
                    break;

                case AccessChangeKind.SetPassword when contained && change.Scope == PrincipalScopes.User && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"ALTER USER {who} WITH PASSWORD = {Literal(change.Password!.Value)}", $"ALTER USER {who} WITH PASSWORD = '********'"));
                    break;

                case AccessChangeKind.CreatePrincipal when !contained && change.Scope == PrincipalScopes.User:
                    var login = change.Options?.Login ?? change.Principal;
                    if (!AccessScript.IsName(login))
                    {
                        return AccessScript.Invalid("The login name is not valid.");
                    }

                    steps.Add(new AccessStep($"CREATE USER {who} FOR LOGIN {Quote(login)}"));
                    break;

                case AccessChangeKind.CreatePrincipal when change.Scope == PrincipalScopes.DatabaseRole:
                    steps.Add(new AccessStep($"CREATE ROLE {who}"));
                    break;

                case AccessChangeKind.AlterPrincipal when change.Scope == PrincipalScopes.Login && change.Options is { } options:
                    steps.Add(new AccessStep($"ALTER LOGIN {who} {(options.CanLogin ? "ENABLE" : "DISABLE")}"));
                    break;

                case AccessChangeKind.SetPassword when change.Scope == PrincipalScopes.Login && AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"ALTER LOGIN {who} WITH PASSWORD = {Literal(change.Password!.Value)}", $"ALTER LOGIN {who} WITH PASSWORD = '********'"));
                    break;

                case AccessChangeKind.DropPrincipal when change.Scope is { } scope:
                    var kind = scope switch
                    {
                        PrincipalScopes.Login => "LOGIN",
                        PrincipalScopes.ServerRole => "SERVER ROLE",
                        PrincipalScopes.User => "USER",
                        _ => "ROLE",
                    };
                    steps.Add(new AccessStep($"DROP {kind} {who}"));
                    break;

                case AccessChangeKind.GrantRole or AccessChangeKind.RevokeRole when AccessScript.IsName(change.Role) && !change.WithOption:
                    var verb = change.Kind == AccessChangeKind.GrantRole ? "ADD" : "DROP";
                    steps.Add(new AccessStep($"ALTER {(server ? "SERVER ROLE" : "ROLE")} {Quote(change.Role!)} {verb} MEMBER {who}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when !server && AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    steps.Add(new AccessStep(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege}{on} TO {who}{(change.WithOption ? " WITH GRANT OPTION" : string.Empty)}"
                        : $"REVOKE {change.Privilege}{on} FROM {who}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete or not offered for SQL Server (role memberships have no ADMIN option).");
            }
        }

        return steps;
    }

    private static DatabaseCommand ContainedPrincipals => Read("""
        SELECT d.name AS name, CASE WHEN d.type = 'R' THEN 0 ELSE 1 END AS can_login, ISNULL(IS_ROLEMEMBER('db_owner', d.name), 0) AS superuser,
               0 AS create_db, 0 AS create_role, 0 AS [replication], 1 AS inherit, NULL AS connection_limit, NULL AS valid_until,
               CASE WHEN d.name = USER_NAME() THEN 1 ELSE 0 END AS is_current,
               CASE WHEN d.is_fixed_role = 1 OR d.name IN ('dbo', 'guest', 'sys', 'INFORMATION_SCHEMA', 'public') THEN 1 ELSE 0 END AS is_system,
               CASE WHEN d.type = 'R' THEN 1 ELSE 0 END AS is_role,
               CASE WHEN d.type = 'R' THEN 'database_role' ELSE 'user' END AS scope
        FROM sys.database_principals d WHERE d.type IN ('S', 'U', 'G', 'R', 'E', 'X')
        ORDER BY d.name
        """);

    private static string Quote(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string Literal(string text) => "N'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    // A privilege on the database itself takes no ON clause.
    private static string? On(AccessChange change) => change.ObjectType switch
    {
        "database" => string.Empty,
        _ when !AccessScript.IsName(change.Object) => null,
        "schema" => $" ON SCHEMA::{Quote(change.Object!)}",
        _ when !AccessScript.IsName(change.Schema) => null,
        _ => $" ON OBJECT::{Quote(change.Schema!)}.{Quote(change.Object!)}",
    };

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
}
