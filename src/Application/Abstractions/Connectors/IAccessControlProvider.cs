using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>One command of a change. The text with the password never leaves this object except to run.</summary>
public sealed class AccessStep
{
    /// <summary>A step; <paramref name="masked"/> is what is shown.</summary>
    public AccessStep(string text, string masked, bool transactional = true)
    {
        Text = text;
        Masked = masked;
        Transactional = transactional;
    }

    /// <summary>A step without a password.</summary>
    public AccessStep(string text)
        : this(text, text)
    {
    }

    /// <summary>The command that runs.</summary>
    public string Text { get; }

    /// <summary>The command as shown.</summary>
    public string Masked { get; }

    /// <summary>Whether it can be undone by the transaction.</summary>
    public bool Transactional { get; }

    /// <inheritdoc />
    public override string ToString() => Masked;
}

/// <summary>What a dialect lets the screen edit.</summary>
/// <param name="Attributes">Names of the <see cref="PrincipalOptions"/> properties that exist here.</param>
/// <param name="Privileges">Privileges that can be granted, by object type.</param>
/// <param name="TransactionalChanges">The changes can be undone together.</param>
/// <param name="Scopes">Scopes of users and of roles, or empty when the server has none.</param>
/// <param name="HostQualifiedNames">A user is written as <c>user@host</c> (MySQL).</param>
/// <param name="AdminOption">A role can be given with the right to give it to others.</param>
/// <param name="Roles">Principals have roles.</param>
/// <param name="SaveNeeded">The server forgets the changes on restart unless its own command saves them.</param>
public sealed record AccessFeatures(
    IReadOnlyList<string> Attributes,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Privileges,
    bool TransactionalChanges,
    IReadOnlyList<string> Scopes,
    bool HostQualifiedNames = false,
    bool AdminOption = true,
    bool Roles = true,
    bool SaveNeeded = false);

/// <summary>
/// Users, roles and privileges (ADR-MDA-069): the catalog reads, with fixed column names, and the commands of a closed list of
/// changes. A connector without it returns <c>null</c> from <see cref="IDatabaseConnector.AccessControl"/>.
/// </summary>
public interface IAccessControlProvider
{
    /// <summary>Grants shown for one principal; the command reads one more, to say when there are others.</summary>
    const int MaxPrivileges = 2000;

    /// <summary>What can be edited.</summary>
    AccessFeatures Features { get; }

    /// <summary>
    /// Every user and role, with the columns <c>name</c>, <c>can_login</c>, <c>superuser</c>, <c>create_db</c>, <c>create_role</c>,
    /// <c>replication</c>, <c>inherit</c>, <c>connection_limit</c>, <c>valid_until</c> (text), <c>is_current</c>,
    /// <c>is_system</c>, <c>is_role</c> and, where the server has scopes, <c>scope</c>. Flags are 0 or 1. Never a password or hash.
    /// </summary>
    DatabaseCommand BuildPrincipalsCommand();

    /// <summary>
    /// Every role membership, with the columns <c>role_name</c>, <c>member_name</c>, <c>admin_option</c> and, with scopes,
    /// <c>scope</c> of the role.
    /// </summary>
    DatabaseCommand BuildMembershipsCommand();

    /// <summary>
    /// What was granted to one principal, to its roles and to <c>PUBLIC</c>, with the columns <c>object_type</c>,
    /// <c>schema_name</c>, <c>object_name</c>, <c>privilege</c>, <c>grantable</c> and <c>grantee</c>.
    /// </summary>
    DatabaseCommand BuildPrivilegesCommand(string principal, string? scope);

    /// <summary>A read whose first value changes how text is written (MySQL: <c>sql_mode</c>), or <c>null</c>.</summary>
    DatabaseCommand? BuildSettingsCommand() => null;

    /// <summary>
    /// The commands of the changes, in order. Names are validated and quoted, privileges come from <see cref="Features"/>,
    /// and there is never <c>CASCADE</c>. <paramref name="settings"/> is the value read by <see cref="BuildSettingsCommand"/>.
    /// </summary>
    Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings);
}

/// <summary>
/// Access control of a server that is not driven by SQL text (ADR-MDA-104): the provider itself reads the rows of the commands
/// it builds and runs its steps, instead of the query executor, which only reads.
/// </summary>
public interface IDirectAccessControlProvider : IAccessControlProvider
{
    /// <summary>The rows of one of the commands built by this provider.</summary>
    Task<Result<IReadOnlyList<Dictionary<string, object?>>>> ReadAsync(
        IDatabaseSession session, DatabaseCommand command, CancellationToken cancellationToken);

    /// <summary>Runs one step once. It refuses a read-only session.</summary>
    Task<Result<Unit>> RunAsync(IDatabaseSession session, AccessStep step, CancellationToken cancellationToken);
}
