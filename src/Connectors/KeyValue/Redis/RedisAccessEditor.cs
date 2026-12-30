using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// ACL users of Redis and Valkey (ADR-MDA-104). There are no roles; a user receives command categories, key patterns and
/// channel patterns. The server keeps them only in memory until <c>ACL SAVE</c> or <c>CONFIG REWRITE</c>. Password hashes the
/// server returns are never read.
/// </summary>
internal sealed class RedisAccessEditor : DirectAccessControl<RedisSession>
{
    private const string Global = "global";

    private const string Key = "key";

    private const string Channel = "channel";

    private static readonly string[] Categories =
    [
        "@read", "@write", "@keyspace", "@string", "@hash", "@list", "@set", "@sortedset", "@stream", "@pubsub",
        "@connection", "@transaction", "@scripting", "@admin", "@dangerous", "@all",
    ];

    public override AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.CanLogin)],
        new Dictionary<string, IReadOnlyList<string>> { [Global] = Categories, [Key] = ["ACCESS"], [Channel] = ["SUBSCRIBE"] },
        TransactionalChanges: false, Scopes: [], AdminOption: false, Roles: false, SaveNeeded: true);

    protected override Result<IReadOnlyList<AccessStep>> Plan(AccessChange change)
    {
        var name = change.Principal;
        if (name.Any(char.IsWhiteSpace))
        {
            return Error.Validation("access.name_invalid", "A Redis user name has no spaces.");
        }

        var state = change.Options is { CanLogin: false } ? "off" : "on";
        switch (change.Kind)
        {
            case AccessChangeKind.CreatePrincipal when change.Options?.CanLogin != false || change.Password is not null:
                return change.Password is { } password
                    ? One($"ACL SETUSER {name} reset {state} >********", "SETUSER", name, "reset", state, ">" + password.Value)
                    : PasswordRequired;
            case AccessChangeKind.CreatePrincipal:
                return Unsupported("A role does not exist in Redis: create a user.");
            case AccessChangeKind.AlterPrincipal:
                return Set(name, state);
            case AccessChangeKind.SetPassword when change.Password is { } renewed:
                return One($"ACL SETUSER {name} resetpass >********", "SETUSER", name, "resetpass", ">" + renewed.Value);
            case AccessChangeKind.DropPrincipal:
                return One($"ACL DELUSER {name}", "DELUSER", name);
            case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege:
                var grant = change.Kind == AccessChangeKind.GrantPrivilege;
                if (change.ObjectType == Global && change.Privilege is { } category && Categories.Contains(category))
                {
                    return Set(name, (grant ? "+" : "-") + category);
                }

                if (grant && change.ObjectType is Key or Channel && change.Object is { Length: > 0 } pattern && !pattern.Any(char.IsWhiteSpace))
                {
                    return Set(name, (change.ObjectType == Key ? "~" : "&") + pattern);
                }

                return Unsupported("Redis removes key and channel patterns only all at once; that is not done here.");
            default:
                return Unsupported("Redis has no roles.");
        }
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(
        RedisSession session, CancellationToken cancellationToken)
    {
        var current = (string?)await ReadAsync(session, cancellationToken, "WHOAMI").ConfigureAwait(false);
        var names = (string[])(await ReadAsync(session, cancellationToken, "USERS").ConfigureAwait(false))!;
        var rows = new List<Dictionary<string, object?>>();
        foreach (var name in names.Take(MaxPrincipals))
        {
            var user = await UserAsync(session, name, cancellationToken).ConfigureAwait(false);
            rows.Add(Principal(
                name, false, canLogin: user.Flags.Contains("on"), superuser: user.Commands.Contains("+@all"), isCurrent: name == current));
        }

        return rows;
    }

    protected override Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(
        RedisSession session, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<Dictionary<string, object?>>>.Success([]));

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        RedisSession session, string principal, CancellationToken cancellationToken)
    {
        var user = await UserAsync(session, principal, cancellationToken).ConfigureAwait(false);
        var rows = user.Commands.Where(c => c.StartsWith('+')).Select(c => Grant(Global, null, "*", c[1..], principal)).ToList();
        rows.AddRange(user.Keys.Select(k => Grant(Key, null, k, "ACCESS", principal)));
        rows.AddRange(user.Channels.Select(c => Grant(Channel, null, c, "SUBSCRIBE", principal)));
        return rows;
    }

    protected override async Task<Result<Unit>> ApplyAsync(RedisSession session, string?[] arguments, CancellationToken cancellationToken)
    {
        // Creating starts with "reset": on an existing user it would wipe the password and every rule.
        if (arguments is ["SETUSER", { } name, "reset", ..])
        {
            try
            {
                if (!(await ReadAsync(session, cancellationToken, "GETUSER", name).ConfigureAwait(false)).IsNull)
                {
                    return AlreadyExists;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return Failure(ex, cancellationToken.IsCancellationRequested);
            }
        }

        try
        {
            await session.Multiplexer.GetDatabase().ExecuteAsync("ACL", [.. arguments.Cast<object>()]).WaitAsync(cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (RedisServerException ex)
        {
            return ItemEditErrors.Rejected(ErrorText.Limit(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    protected override Error Failure(Exception exception, bool cancelled) => RedisErrors.From(exception, cancelled);

    private static Result<IReadOnlyList<AccessStep>> Set(string name, string rule) => One($"ACL SETUSER {name} {rule}", "SETUSER", name, rule);

    private static Task<RedisResult> ReadAsync(RedisSession session, CancellationToken cancellationToken, params object[] arguments) =>
        session.Multiplexer.GetDatabase().ExecuteAsync("ACL", arguments).WaitAsync(cancellationToken);

    // GETUSER answers name and value pairs; "passwords" is skipped on purpose.
    private static async Task<(string[] Flags, string[] Commands, string[] Keys, string[] Channels)> UserAsync(
        RedisSession session, string name, CancellationToken cancellationToken)
    {
        var reply = (RedisResult[])(await ReadAsync(session, cancellationToken, "GETUSER", name).ConfigureAwait(false))!;
        string[] flags = [], commands = [], keys = [], channels = [];
        for (var i = 0; i + 1 < reply.Length; i += 2)
        {
            switch ((string?)reply[i])
            {
                case "flags": flags = Words(reply[i + 1]); break;
                case "commands": commands = Words(reply[i + 1]); break;
                case "keys": keys = [.. Words(reply[i + 1]).Select(k => k.TrimStart('~'))]; break;
                case "channels": channels = [.. Words(reply[i + 1]).Select(c => c.TrimStart('&'))]; break;
            }
        }

        return (flags, commands, keys, channels);
    }

    // Redis 6 answers lists, Redis 7 one text with spaces.
    private static string[] Words(RedisResult value) => value.Resp2Type == ResultType.Array
        ? [.. ((RedisResult[])value!).Select(v => (string)v!)]
        : ((string?)value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
