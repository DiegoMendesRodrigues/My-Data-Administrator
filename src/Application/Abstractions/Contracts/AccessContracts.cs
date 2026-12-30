using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Access;

/// <summary>Where a principal lives, on servers that separate it (SQL Server); <c>null</c> elsewhere.</summary>
public static class PrincipalScopes
{
    /// <summary>A login of the server.</summary>
    public const string Login = "login";

    /// <summary>A role of the server.</summary>
    public const string ServerRole = "server_role";

    /// <summary>A user of the database.</summary>
    public const string User = "user";

    /// <summary>A role of the database.</summary>
    public const string DatabaseRole = "database_role";
}

/// <summary>A user or role of the server.</summary>
/// <param name="Name">Name; on MySQL and MariaDB, <c>user@host</c>.</param>
/// <param name="CanLogin">Whether it can connect (not locked or disabled).</param>
/// <param name="Superuser">Superuser.</param>
/// <param name="CreateDatabase">May create databases.</param>
/// <param name="CreateRole">May create roles.</param>
/// <param name="Replication">May start replication.</param>
/// <param name="Inherit">Receives the privileges of its roles.</param>
/// <param name="ConnectionLimit">Connections allowed at once; -1 or 0 for no limit.</param>
/// <param name="ValidUntil">When the password expires, as the server writes it.</param>
/// <param name="IsCurrent">The user of this connection.</param>
/// <param name="IsSystem">Created by the server.</param>
/// <param name="Scope">One of <see cref="PrincipalScopes"/>, or <c>null</c>.</param>
/// <param name="IsRole">A role rather than a user.</param>
public sealed record PrincipalDto(
    string Name, bool CanLogin, bool Superuser, bool CreateDatabase, bool CreateRole, bool Replication, bool Inherit,
    long? ConnectionLimit, string? ValidUntil, bool IsCurrent, bool IsSystem, string? Scope = null, bool IsRole = false);

/// <summary>A role membership.</summary>
/// <param name="Name">The other side: the role, or the member.</param>
/// <param name="AdminOption">Whether the member may grant the role to others.</param>
public sealed record MembershipDto(string Name, bool AdminOption);

/// <summary>A privilege granted on an object.</summary>
/// <param name="ObjectType">database, schema, table, view, sequence, column, default or global.</param>
/// <param name="Schema">Schema, if the object has one.</param>
/// <param name="Object">Object name.</param>
/// <param name="Privilege">Privilege name; a denial of SQL Server is <c>DENY name</c>.</param>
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

/// <summary>A password being set. It never writes itself out.</summary>
public sealed class NewPassword
{
    /// <summary>Holds the typed value.</summary>
    public NewPassword(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>The typed value.</summary>
    public string Value { get; }

    /// <inheritdoc />
    public override string ToString() => "********";
}

/// <summary>The kinds of change (ADR-MDA-069): a closed list.</summary>
public enum AccessChangeKind
{
    /// <summary>A new user or role.</summary>
    CreatePrincipal,

    /// <summary>New attributes.</summary>
    AlterPrincipal,

    /// <summary>Removal.</summary>
    DropPrincipal,

    /// <summary>A new password.</summary>
    SetPassword,

    /// <summary>Membership given.</summary>
    GrantRole,

    /// <summary>Membership taken.</summary>
    RevokeRole,

    /// <summary>Privilege given.</summary>
    GrantPrivilege,

    /// <summary>Privilege taken.</summary>
    RevokePrivilege,
}

/// <summary>The attributes of a user or role; a dialect ignores what it does not have.</summary>
/// <param name="CanLogin">May connect.</param>
/// <param name="Superuser">Superuser (PostgreSQL).</param>
/// <param name="CreateDatabase">May create databases (PostgreSQL).</param>
/// <param name="CreateRole">May create roles (PostgreSQL).</param>
/// <param name="Replication">May replicate (PostgreSQL).</param>
/// <param name="Inherit">Inherits from its roles (PostgreSQL).</param>
/// <param name="ConnectionLimit">Connections at once; <c>null</c> for no limit.</param>
/// <param name="ValidUntil">Password expiry, <c>yyyy-MM-dd</c> or with time (PostgreSQL); <c>null</c> for none.</param>
/// <param name="Login">The login a new database user belongs to (SQL Server).</param>
public sealed record PrincipalOptions(
    bool CanLogin, bool Superuser = false, bool CreateDatabase = false, bool CreateRole = false, bool Replication = false,
    bool Inherit = true, long? ConnectionLimit = null, string? ValidUntil = null, string? Login = null);

/// <summary>One change. Only the fields of its kind are read.</summary>
/// <param name="Kind">What changes.</param>
/// <param name="Principal">The user or role.</param>
/// <param name="Scope">Scope of the principal (SQL Server).</param>
/// <param name="Role">The role, for memberships.</param>
/// <param name="ObjectType">database, schema, table, view, sequence or global, for privileges.</param>
/// <param name="Schema">Schema of the object.</param>
/// <param name="Object">Object name.</param>
/// <param name="Privilege">Privilege name.</param>
/// <param name="WithOption">With the admin or grant option.</param>
/// <param name="Options">Attributes, for create and alter.</param>
/// <param name="Password">Password, for create and set password.</param>
public sealed record AccessChange(
    AccessChangeKind Kind,
    string Principal,
    string? Scope = null,
    string? Role = null,
    string? ObjectType = null,
    string? Schema = null,
    string? Object = null,
    string? Privilege = null,
    bool WithOption = false,
    PrincipalOptions? Options = null,
    NewPassword? Password = null);

/// <summary>What would go wrong for someone (ADR-MDA-069): a warning, never a block.</summary>
public enum AccessWarningKind
{
    /// <summary>The user of this connection loses something.</summary>
    OwnAccess,

    /// <summary>A user loses the right to connect.</summary>
    LosesLogin,

    /// <summary>A user or role is removed.</summary>
    Drop,

    /// <summary>PUBLIC changes, so everyone does.</summary>
    Public,

    /// <summary>No superuser would be left.</summary>
    LastSuperuser,

    /// <summary>A step runs outside the transaction, so the change may be partial.</summary>
    Partial,

    /// <summary>The server forgets the change on restart unless it is saved there.</summary>
    NotSaved,
}

/// <summary>The preview of a set of changes.</summary>
/// <param name="Script">The commands, with passwords masked.</param>
/// <param name="Destructive">Something is removed.</param>
/// <param name="Atomic">All or nothing.</param>
/// <param name="Warnings">What to look at.</param>
/// <param name="Confirmation">Token for the apply.</param>
public sealed record AccessPreviewDto(
    IReadOnlyList<string> Script, bool Destructive, bool Atomic, IReadOnlyList<AccessWarningKind> Warnings,
    ConfirmationRequestDto Confirmation);

/// <summary>The outcome of applying changes.</summary>
/// <param name="Applied">Everything was applied.</param>
/// <param name="StepsApplied">Steps that stayed.</param>
/// <param name="Steps">Steps in the script.</param>
/// <param name="ErrorCode">Stable code of the failure.</param>
/// <param name="ErrorMessage">Message of the failure, without the command.</param>
public sealed record AccessApplyResultDto(bool Applied, int StepsApplied, int Steps, string? ErrorCode, string? ErrorMessage);
