using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>
/// Users and roles of a server that is not driven by SQL text (ADR-MDA-104): the reads give rows with the columns of
/// <see cref="IAccessControlProvider"/>, and a step is a list of arguments that only its provider runs. The masked text of a
/// step says everything the step does, except the password, because the confirmation is bound to it.
/// </summary>
/// <typeparam name="TSession">Session of the connector.</typeparam>
public abstract class DirectAccessControl<TSession> : IDirectAccessControlProvider
    where TSession : ReadOnlyDatabaseSession
{
    private const string Principals = "principals";

    private const string Memberships = "memberships";

    private const string Privileges = "privileges";

    /// <summary>Most principals read.</summary>
    protected const int MaxPrincipals = 2000;

    /// <inheritdoc />
    public abstract AccessFeatures Features { get; }

    /// <inheritdoc />
    public DatabaseCommand BuildPrincipalsCommand() => Command(Principals, null);

    /// <inheritdoc />
    public DatabaseCommand BuildMembershipsCommand() => Command(Memberships, null);

    /// <inheritdoc />
    public DatabaseCommand BuildPrivilegesCommand(string principal, string? scope) => Command(Privileges, principal);

    /// <inheritdoc />
    public Result<IReadOnlyList<AccessStep>> BuildScript(IReadOnlyList<AccessChange> changes, string? settings)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var steps = new List<AccessStep>();
        foreach (var change in changes)
        {
            if (!IsName(change.Principal) || (change.Role is { } role && !IsName(role)))
            {
                return Error.Validation("access.name_invalid", "A name takes up to 200 characters and no spaces at the ends or control characters.");
            }

            var planned = Plan(change);
            if (planned.IsFailure)
            {
                return planned.Error!;
            }

            steps.AddRange(planned.Value);
        }

        return steps;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> ReadAsync(
        IDatabaseSession session, DatabaseCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (session is not TSession own)
        {
            return Error.Validation("access.session", "The session belongs to another connector.");
        }

        try
        {
            return command.Text switch
            {
                Principals => await PrincipalsAsync(own, cancellationToken).ConfigureAwait(false),
                Memberships => await MembershipsAsync(own, cancellationToken).ConfigureAwait(false),
                _ => await GrantsAsync(own, (string)command.Parameters["principal"]!, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Failure(ex, cancellationToken.IsCancellationRequested);
        }
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> RunAsync(IDatabaseSession session, AccessStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (session is not TSession own || !own.IsOpen)
        {
            return Error.Validation("access.session", "The session is closed or belongs to another connector.");
        }

        if (own.ReadOnly)
        {
            return Error.Forbidden("access.read_only", "The connection is read-only; nothing was written.");
        }

        return cancellationToken.IsCancellationRequested
            ? Error.Cancelled
            : await ApplyAsync(own, JsonSerializer.Deserialize<string?[]>(step.Text)!, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The steps of one change.</summary>
    protected abstract Result<IReadOnlyList<AccessStep>> Plan(AccessChange change);

    /// <summary>Every user and role.</summary>
    protected abstract Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(TSession session, CancellationToken cancellationToken);

    /// <summary>Every role membership.</summary>
    protected abstract Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(TSession session, CancellationToken cancellationToken);

    /// <summary>What was granted to one principal.</summary>
    protected abstract Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        TSession session, string principal, CancellationToken cancellationToken);

    /// <summary>Sends one write once.</summary>
    protected abstract Task<Result<Unit>> ApplyAsync(TSession session, string?[] arguments, CancellationToken cancellationToken);

    /// <summary>The error of a read that threw.</summary>
    protected abstract Error Failure(Exception exception, bool cancelled);

    /// <summary>A step with the text shown and the arguments that run.</summary>
    protected static AccessStep Step(string masked, params string?[] arguments) =>
        new(JsonSerializer.Serialize(arguments), masked, transactional: false);

    /// <summary>The list with one step.</summary>
    protected static Result<IReadOnlyList<AccessStep>> One(string masked, params string?[] arguments) =>
        Result<IReadOnlyList<AccessStep>>.Success([Step(masked, arguments)]);

    /// <summary>What this server does not do.</summary>
    protected static Error Unsupported(string message) => Error.Unsupported("access.unsupported_change", message);

    /// <summary>A new password is needed.</summary>
    protected static Error PasswordRequired { get; } = Error.Validation("access.password_required", "Type a password for the new user.");

    /// <summary>A row of <see cref="IAccessControlProvider.BuildPrincipalsCommand"/>.</summary>
    protected Dictionary<string, object?> Principal(
        string name, bool isRole, bool canLogin = true, bool superuser = false, bool isCurrent = false, bool isSystem = false) => new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name,
            ["scope"] = Features.Scopes.Count == 0 ? null : isRole ? PrincipalScopes.DatabaseRole : PrincipalScopes.User,
            ["is_role"] = isRole ? 1 : 0,
            ["can_login"] = !isRole && canLogin ? 1 : 0,
            ["superuser"] = superuser ? 1 : 0,
            ["is_current"] = isCurrent ? 1 : 0,
            ["is_system"] = isSystem ? 1 : 0,
        };

    /// <summary>A row of <see cref="IAccessControlProvider.BuildMembershipsCommand"/>.</summary>
    protected static Dictionary<string, object?> Membership(string role, string member) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["role_name"] = role,
        ["member_name"] = member,
    };

    /// <summary>A row of <see cref="IAccessControlProvider.BuildPrivilegesCommand"/>.</summary>
    protected static Dictionary<string, object?> Grant(string type, string? schema, string? name, string privilege, string grantee) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["object_type"] = type,
        ["schema_name"] = schema,
        ["object_name"] = name,
        ["privilege"] = privilege,
        ["grantee"] = grantee,
    };

    /// <summary>A create never replaces what is already there.</summary>
    protected static Error AlreadyExists { get; } = ItemEditErrors.Rejected("a user with this name already exists.");

    // "." and ".." would change the path of an HTTP request ("up one level").
    private static bool IsName(string name) =>
        name.Length is > 0 and <= 200 && name is not ("." or "..") && name == name.Trim() && !name.Any(char.IsControl);

    private static DatabaseCommand Command(string text, string? principal) =>
        new(text, principal is null ? new Dictionary<string, object?>() : new Dictionary<string, object?> { ["principal"] = principal }, null, true);
}
