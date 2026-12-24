using System.Globalization;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// PostgreSQL 10+ (ADR-MDA-069). Reads <c>pg_roles</c> (never <c>pg_authid</c>, which holds the password hashes) and the access
/// control lists of the catalogs; an object without a list has the default privileges of PostgreSQL, given by <c>acldefault</c>.
/// </summary>
public sealed partial class PostgreSqlAccessControl : IAccessControlProvider
{
    private static readonly IReadOnlyList<string> TablePrivileges =
        ["SELECT", "INSERT", "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER"];

    /// <inheritdoc />
    public AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin), nameof(PrincipalOptions.Superuser), nameof(PrincipalOptions.CreateDatabase),
            nameof(PrincipalOptions.CreateRole), nameof(PrincipalOptions.Replication), nameof(PrincipalOptions.Inherit),
            nameof(PrincipalOptions.ConnectionLimit), nameof(PrincipalOptions.ValidUntil)],
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["database"] = ["CONNECT", "CREATE", "TEMPORARY"],
            ["schema"] = ["USAGE", "CREATE"],
            ["table"] = TablePrivileges,
            ["view"] = TablePrivileges,
            ["sequence"] = ["USAGE", "SELECT", "UPDATE"],
        },
        TransactionalChanges: true,
        Scopes: []);

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            if (!AccessScript.IsName(change.Principal) || IsReserved(change.Principal))
            {
                return AccessScript.Invalid("This user or role name cannot be changed here.");
            }

            var who = Quote(change.Principal);
            switch (change.Kind)
            {
                case AccessChangeKind.CreatePrincipal or AccessChangeKind.AlterPrincipal when change.Options is { } options:
                    {
                        if (Attributes(options) is not { } attributes)
                        {
                            return AccessScript.Invalid("The connection limit or the expiry date is not valid.");
                        }

                        var verb = change.Kind == AccessChangeKind.CreatePrincipal ? "CREATE" : "ALTER";
                        var text = $"{verb} ROLE {who} WITH {attributes}";
                        if (change.Password is null)
                        {
                            steps.Add(new AccessStep(text));
                        }
                        else if (change.Kind == AccessChangeKind.CreatePrincipal && AccessScript.IsPassword(change.Password))
                        {
                            steps.Add(new AccessStep($"{text} PASSWORD '{ScramSha256.Verifier(change.Password.Value)}'", $"{text} PASSWORD '********'"));
                        }
                        else
                        {
                            return AccessScript.Invalid("The password is not valid.");
                        }

                        break;
                    }

                case AccessChangeKind.SetPassword when AccessScript.IsPassword(change.Password):
                    steps.Add(new AccessStep(
                        $"ALTER ROLE {who} WITH PASSWORD '{ScramSha256.Verifier(change.Password!.Value)}'",
                        $"ALTER ROLE {who} WITH PASSWORD '********'"));
                    break;

                case AccessChangeKind.DropPrincipal:
                    steps.Add(new AccessStep($"DROP ROLE {who}"));
                    break;

                case AccessChangeKind.GrantRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"GRANT {Quote(change.Role!)} TO {who}{(change.WithOption ? " WITH ADMIN OPTION" : string.Empty)}"));
                    break;

                case AccessChangeKind.RevokeRole when AccessScript.IsName(change.Role):
                    steps.Add(new AccessStep($"REVOKE {Quote(change.Role!)} FROM {who}"));
                    break;

                case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                    when AccessScript.IsPrivilege(Features.Privileges, change) && On(change) is { } on:
                    steps.Add(new AccessStep(change.Kind == AccessChangeKind.GrantPrivilege
                        ? $"GRANT {change.Privilege} ON {on} TO {who}{(change.WithOption ? " WITH GRANT OPTION" : string.Empty)}"
                        : $"REVOKE {change.Privilege} ON {on} FROM {who}"));
                    break;

                default:
                    return AccessScript.Invalid("The change is incomplete or not offered for PostgreSQL.");
            }
        }

        return steps;
    }

    private static bool IsReserved(string name) =>
        name.StartsWith("pg_", StringComparison.Ordinal) || string.Equals(name, "public", StringComparison.OrdinalIgnoreCase);

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string? On(AccessChange change)
    {
        if (!AccessScript.IsName(change.Object))
        {
            return null;
        }

        return change.ObjectType switch
        {
            "database" => $"DATABASE {Quote(change.Object!)}",
            "schema" => $"SCHEMA {Quote(change.Object!)}",
            _ when !AccessScript.IsName(change.Schema) => null,
            "sequence" => $"SEQUENCE {Quote(change.Schema!)}.{Quote(change.Object!)}",
            _ => $"TABLE {Quote(change.Schema!)}.{Quote(change.Object!)}",
        };
    }

    private static string? Attributes(PrincipalOptions options)
    {
        static string Word(bool on, string name) => on ? name : "NO" + name;
        if (options.ConnectionLimit is < 0 or > 100_000 || (options.ValidUntil is { } until && !Expiry().IsMatch(until)))
        {
            return null;
        }

        var text = string.Join(' ',
            Word(options.CanLogin, "LOGIN"), Word(options.Superuser, "SUPERUSER"), Word(options.CreateDatabase, "CREATEDB"),
            Word(options.CreateRole, "CREATEROLE"), Word(options.Replication, "REPLICATION"), Word(options.Inherit, "INHERIT"),
            "CONNECTION LIMIT " + (options.ConnectionLimit ?? -1).ToString(CultureInfo.InvariantCulture));
        return $"{text} VALID UNTIL '{options.ValidUntil ?? "infinity"}'";
    }

    [GeneratedRegex("^(infinity|[0-9]{4}-[0-9]{2}-[0-9]{2}([ T][0-9]{2}:[0-9]{2}(:[0-9]{2}(\\.[0-9]+)?)?([+-][0-9]{2}(:?[0-9]{2})?)?)?)$")]
    private static partial Regex Expiry();
    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read("""
        SELECT rolname AS name, rolcanlogin::int AS can_login, rolsuper::int AS superuser, rolcreatedb::int AS create_db,
               rolcreaterole::int AS create_role, rolreplication::int AS replication, rolinherit::int AS inherit,
               rolconnlimit AS connection_limit, rolvaliduntil::text AS valid_until,
               (rolname = current_user)::int AS is_current, (rolname LIKE 'pg\_%')::int AS is_system, (NOT rolcanlogin)::int AS is_role
        FROM pg_roles ORDER BY rolname
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => Read("""
        SELECT r.rolname AS role_name, m.rolname AS member_name, a.admin_option::int AS admin_option
        FROM pg_auth_members a
        JOIN pg_roles r ON r.oid = a.roleid
        JOIN pg_roles m ON m.oid = a.member
        ORDER BY 1, 2
        """);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => new(
        """
        WITH RECURSIVE roles(oid) AS (
            SELECT oid FROM pg_roles WHERE rolname = @principal
            UNION
            SELECT a.roleid FROM pg_auth_members a JOIN roles ON a.member = roles.oid
        ),
        grants(object_type, schema_name, object_name, acl) AS (
            SELECT 'database', NULL::name, d.datname, COALESCE(d.datacl, acldefault('d', d.datdba))
            FROM pg_database d WHERE d.datname = current_database()
            UNION ALL
            SELECT 'schema', NULL::name, n.nspname, COALESCE(n.nspacl, acldefault('n', n.nspowner))
            FROM pg_namespace n WHERE n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
            UNION ALL
            SELECT CASE WHEN c.relkind IN ('v', 'm') THEN 'view' WHEN c.relkind = 'S' THEN 'sequence' ELSE 'table' END,
                   n.nspname, c.relname,
                   COALESCE(c.relacl, acldefault((CASE WHEN c.relkind = 'S' THEN 's' ELSE 'r' END)::"char", c.relowner))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'v', 'm', 'f', 'S') AND n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
            UNION ALL
            SELECT 'column', n.nspname, (c.relname || '.' || a.attname)::name, a.attacl
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE a.attacl IS NOT NULL AND NOT a.attisdropped
            UNION ALL
            SELECT 'default', n.nspname,
                   (CASE d.defaclobjtype WHEN 'r' THEN 'tables' WHEN 'S' THEN 'sequences' WHEN 'f' THEN 'functions'
                         WHEN 'T' THEN 'types' ELSE 'schemas' END)::name,
                   d.defaclacl
            FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace
        )
        SELECT g.object_type, g.schema_name::text, g.object_name::text, x.privilege_type AS privilege,
               x.is_grantable::int AS grantable, COALESCE(r.rolname, 'PUBLIC')::text AS grantee
        FROM grants g
        CROSS JOIN LATERAL aclexplode(g.acl) x
        LEFT JOIN pg_roles r ON r.oid = x.grantee
        WHERE x.grantee = 0 OR x.grantee IN (SELECT oid FROM roles)
        ORDER BY 1, 2, 3, 4, 6
        LIMIT 2001
        """,
        new Dictionary<string, object?> { ["principal"] = principal }, null, true);

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
}
