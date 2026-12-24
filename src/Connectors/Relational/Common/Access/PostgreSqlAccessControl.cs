using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// PostgreSQL 10+ (ADR-MDA-069). Reads <c>pg_roles</c> (never <c>pg_authid</c>, which holds the password hashes) and the access
/// control lists of the catalogs; an object without a list has the default privileges of PostgreSQL, given by <c>acldefault</c>.
/// </summary>
public sealed class PostgreSqlAccessControl : IAccessControlProvider
{
    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Read("""
        SELECT rolname AS name, rolcanlogin::int AS can_login, rolsuper::int AS superuser, rolcreatedb::int AS create_db,
               rolcreaterole::int AS create_role, rolreplication::int AS replication, rolinherit::int AS inherit,
               rolconnlimit AS connection_limit, rolvaliduntil::text AS valid_until,
               (rolname = current_user)::int AS is_current, (rolname LIKE 'pg\_%')::int AS is_system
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
    public DatabaseCommand BuildPrivilegesCommand(string principal) => new(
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
