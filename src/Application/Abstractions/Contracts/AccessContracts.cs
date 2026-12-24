namespace MyDataAdministrator.Application.Contracts.Access;

/// <summary>A user or role of the server.</summary>
/// <param name="Name">Name.</param>
/// <param name="CanLogin">Whether it can connect: a user; otherwise a role.</param>
/// <param name="Superuser">Superuser.</param>
/// <param name="CreateDatabase">May create databases.</param>
/// <param name="CreateRole">May create roles.</param>
/// <param name="Replication">May start replication.</param>
/// <param name="Inherit">Receives the privileges of its roles.</param>
/// <param name="ConnectionLimit">Connections allowed at once; -1 for no limit.</param>
/// <param name="ValidUntil">When the password expires, as the server writes it.</param>
/// <param name="IsCurrent">The user of this connection.</param>
/// <param name="IsSystem">Created by the server.</param>
public sealed record PrincipalDto(
    string Name, bool CanLogin, bool Superuser, bool CreateDatabase, bool CreateRole, bool Replication, bool Inherit,
    long? ConnectionLimit, string? ValidUntil, bool IsCurrent, bool IsSystem);

/// <summary>A role membership.</summary>
/// <param name="Name">The other side: the role, or the member.</param>
/// <param name="AdminOption">Whether the member may grant the role to others.</param>
public sealed record MembershipDto(string Name, bool AdminOption);

/// <summary>A privilege granted on an object.</summary>
/// <param name="ObjectType">database, schema, table, view, sequence, column or default.</param>
/// <param name="Schema">Schema, if the object has one.</param>
/// <param name="Object">Object name.</param>
/// <param name="Privilege">Privilege name.</param>
/// <param name="Grantable">With the grant option.</param>
/// <param name="Grantee">Who received it: the principal, one of its roles or PUBLIC.</param>
/// <param name="Direct">Granted to the principal itself.</param>
public sealed record PrivilegeDto(
    string ObjectType, string? Schema, string? Object, string Privilege, bool Grantable, string Grantee, bool Direct);

/// <summary>Everything read about one user or role.</summary>
/// <param name="Principal">Attributes.</param>
/// <param name="MemberOf">Roles it belongs to directly.</param>
/// <param name="Members">Who belongs to it directly.</param>
/// <param name="Privileges">Grants that reach it.</param>
/// <param name="Truncated">The server had more grants than the application reads.</param>
/// <param name="CollectedAtUtc">When it was read.</param>
public sealed record PrincipalDetailsDto(
    PrincipalDto Principal,
    IReadOnlyList<MembershipDto> MemberOf,
    IReadOnlyList<MembershipDto> Members,
    IReadOnlyList<PrivilegeDto> Privileges,
    bool Truncated,
    DateTimeOffset CollectedAtUtc);
