namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// The catalog reads about users, roles and privileges (ADR-MDA-069). The column names are fixed so the application layer can
/// read every dialect the same way. A connector without it returns <c>null</c> from <see cref="IDatabaseConnector.AccessControl"/>.
/// </summary>
public interface IAccessControlProvider
{
    /// <summary>Grants shown for one principal; the command reads one more, to say when there are others.</summary>
    const int MaxPrivileges = 2000;

    /// <summary>
    /// Every user and role, with the columns <c>name</c>, <c>can_login</c>, <c>superuser</c>, <c>create_db</c>, <c>create_role</c>,
    /// <c>replication</c>, <c>inherit</c>, <c>connection_limit</c>, <c>valid_until</c> (text), <c>is_current</c> and
    /// <c>is_system</c>. Flags are 0 or 1. Never a password or its hash.
    /// </summary>
    DatabaseCommand BuildPrincipalsCommand();

    /// <summary>Every role membership, with the columns <c>role_name</c>, <c>member_name</c> and <c>admin_option</c> (0 or 1).</summary>
    DatabaseCommand BuildMembershipsCommand();

    /// <summary>
    /// What was granted to one principal, to the roles it belongs to and to <c>PUBLIC</c>, with the columns <c>object_type</c>
    /// (<c>database</c>, <c>schema</c>, <c>table</c>, <c>view</c>, <c>sequence</c>, <c>column</c> or <c>default</c>),
    /// <c>schema_name</c>, <c>object_name</c>, <c>privilege</c>, <c>grantable</c> (0 or 1) and <c>grantee</c>.
    /// </summary>
    DatabaseCommand BuildPrivilegesCommand(string principal);
}
