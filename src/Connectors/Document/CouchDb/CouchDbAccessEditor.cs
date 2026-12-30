using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Users of CouchDB (ADR-MDA-104): the documents of <c>_users</c>, the administrators of the node and the <c>_security</c> of
/// each database. A role exists only as a name given to users or databases.
/// </summary>
internal sealed class CouchDbAccessEditor : DirectAccessControl<CouchDbSession>
{
    private const string Prefix = "org.couchdb.user:";

    private const string Admins = "_node/_local/_config/admins";

    private const string Member = "MEMBER";

    private const string Admin = "ADMIN";

    private const int MaxDatabases = 200;

    public override AccessFeatures Features { get; } = new(
        [nameof(PrincipalOptions.Superuser)],
        new Dictionary<string, IReadOnlyList<string>> { ["database"] = [Member, Admin] },
        TransactionalChanges: false, Scopes: [PrincipalScopes.User, PrincipalScopes.DatabaseRole], AdminOption: false);

    protected override Result<IReadOnlyList<AccessStep>> Plan(AccessChange change)
    {
        var name = change.Principal;
        var isRole = change.Scope == PrincipalScopes.DatabaseRole;
        switch (change.Kind)
        {
            case AccessChangeKind.CreatePrincipal when !isRole:
                if (change.Password is not { } password)
                {
                    return PasswordRequired;
                }

                return change.Options is { Superuser: true }
                    ? One($"create node administrator {name}, password ********", "admin", name, password.Value)
                    : One($"create user {name}, password ********", "create", name, password.Value);
            case AccessChangeKind.CreatePrincipal:
                return Unsupported("A CouchDB role is only a name: it appears when a user or a database has it.");
            case AccessChangeKind.DropPrincipal when !isRole:
                return One($"delete user {name}", "drop", name);
            case AccessChangeKind.SetPassword when !isRole && change.Password is { } renewed:
                return One($"change password of {name} to ********", "password", name, renewed.Value);
            case AccessChangeKind.AlterPrincipal when change.Options is { Superuser: false }:
                return One($"remove node administrator {name}", "unadmin", name);
            case AccessChangeKind.AlterPrincipal:
                return Unsupported("To make an administrator of the node, create it with a password.");
            case AccessChangeKind.GrantRole or AccessChangeKind.RevokeRole when !isRole && change.Role is { } role:
                var verb = change.Kind == AccessChangeKind.GrantRole ? "role+" : "role-";
                return One($"{(verb == "role+" ? "give" : "take")} role {role}: {name}", verb, name, role);
            case AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
                when change is { ObjectType: "database", Object: { Length: > 0 } database, Privilege: Member or Admin }
                    && CouchDbNames.IsDatabase(database):
                var grant = change.Kind == AccessChangeKind.GrantPrivilege;
                var list = change.Privilege == Admin ? "admins" : "members";
                var field = isRole ? "roles" : "names";
                return One($"{(grant ? "add to" : "remove from")} {database}/_security {list}.{field}: {name}",
                    grant ? "security+" : "security-", name, database, list, field);
            default:
                return Unsupported("CouchDB does not make this change.");
        }
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(
        CouchDbSession session, CancellationToken cancellationToken)
    {
        var users = await UsersAsync(session, cancellationToken).ConfigureAwait(false);
        if (users.IsFailure)
        {
            return users.Error!;
        }

        string? current = null;
        using (var mine = await CouchDbHttp.GetAsync(session.Client, "_session", cancellationToken).ConfigureAwait(false) is { IsSuccess: true } read ? read.Value : null)
        {
            current = mine?.RootElement.GetProperty("userCtx").GetProperty("name").GetString();
        }

        // Only an administrator of the node sees the administrators; the values are password hashes and are not read.
        var admins = new HashSet<string>(StringComparer.Ordinal);
        var listed = await CouchDbHttp.GetAsync(session.Client, Admins, cancellationToken).ConfigureAwait(false);
        if (listed.IsSuccess)
        {
            using var document = listed.Value;
            admins.UnionWith(document.RootElement.EnumerateObject().Select(p => p.Name));
        }

        var rows = users.Value.Keys.Union(admins).Take(MaxPrincipals)
            .Select(n => Principal(n, false, superuser: admins.Contains(n), isCurrent: n == current)).ToList();
        var roles = new SortedSet<string>(users.Value.Values.SelectMany(r => r), StringComparer.Ordinal);
        foreach (var (_, security) in await SecuritiesAsync(session, cancellationToken).ConfigureAwait(false))
        {
            roles.UnionWith(Names(security, "admins", "roles").Concat(Names(security, "members", "roles")));
        }

        rows.AddRange(roles.Select(r => Principal(r, true, isSystem: r.StartsWith('_'))));
        return rows;
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(
        CouchDbSession session, CancellationToken cancellationToken)
    {
        var users = await UsersAsync(session, cancellationToken).ConfigureAwait(false);
        return users.IsFailure
            ? users.Error!
            : users.Value.SelectMany(u => u.Value.Select(r => Membership(r, u.Key))).ToList();
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        CouchDbSession session, string principal, CancellationToken cancellationToken)
    {
        var users = await UsersAsync(session, cancellationToken).ConfigureAwait(false);
        if (users.IsFailure)
        {
            return users.Error!;
        }

        var isUser = users.Value.TryGetValue(principal, out var roles);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var (database, security) in await SecuritiesAsync(session, cancellationToken).ConfigureAwait(false))
        {
            foreach (var (list, privilege) in new[] { ("members", Member), ("admins", Admin) })
            {
                if (Names(security, list, isUser ? "names" : "roles").Contains(principal))
                {
                    rows.Add(Grant("database", null, database, privilege, principal));
                }

                rows.AddRange(Names(security, list, "roles").Where(r => isUser && roles!.Contains(r))
                    .Select(r => Grant("database", null, database, privilege, r)));
            }
        }

        return rows;
    }

    protected override async Task<Result<Unit>> ApplyAsync(CouchDbSession session, string?[] arguments, CancellationToken cancellationToken)
    {
        var (verb, name) = (arguments[0]!, arguments[1]!);
        var document = "_users/" + Uri.EscapeDataString(Prefix + name);
        var admin = Admins + "/" + Uri.EscapeDataString(name);
        switch (verb)
        {
            case "create":
                var created = new JsonObject { ["name"] = name, ["password"] = arguments[2], ["roles"] = new JsonArray(), ["type"] = "user" };
                return await CouchDbHttp.WriteAsync(session.Client, HttpMethod.Put, document, created.ToJsonString(), cancellationToken).ConfigureAwait(false);
            case "admin":
                // The configuration takes a PUT over an existing administrator, so it is looked up first; no list, no write.
                var current = await CouchDbHttp.GetAsync(session.Client, Admins, cancellationToken).ConfigureAwait(false);
                if (current.IsFailure)
                {
                    return current.Error!;
                }

                using (current.Value)
                {
                    if (current.Value.RootElement.TryGetProperty(name, out _))
                    {
                        return AlreadyExists;
                    }
                }

                return await CouchDbHttp.WriteAsync(session.Client, HttpMethod.Put, admin, JsonSerializer.Serialize(arguments[2]), cancellationToken).ConfigureAwait(false);
            case "unadmin":
                return await CouchDbHttp.WriteAsync(session.Client, HttpMethod.Delete, admin, null, cancellationToken).ConfigureAwait(false);
            case "security+" or "security-":
                return await SecurityAsync(session, verb == "security+", name, arguments[2]!, arguments[3]!, arguments[4]!, cancellationToken).ConfigureAwait(false);
        }

        // An administrator of the node has its password and removal in the configuration. It is only taken as one when the
        // server lists it, so that a failed read of a user never creates an administrator.
        if (verb is "password" or "drop" && await IsAdminAsync(session, name, cancellationToken).ConfigureAwait(false))
        {
            var changed = await CouchDbHttp.WriteAsync(
                session.Client, verb == "drop" ? HttpMethod.Delete : HttpMethod.Put, admin,
                verb == "drop" ? null : JsonSerializer.Serialize(arguments[2]), cancellationToken).ConfigureAwait(false);
            var alsoUser = await CouchDbHttp.GetAsync(session.Client, document, cancellationToken).ConfigureAwait(false);
            if (alsoUser.IsSuccess)
            {
                alsoUser.Value.Dispose();
            }

            if (changed.IsFailure || verb == "password" || alsoUser.IsFailure)
            {
                return changed;
            }
        }

        var read = await CouchDbHttp.GetAsync(session.Client, document, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        using var found = read.Value;
        var user = JsonNode.Parse(found.RootElement.GetRawText())!.AsObject();
        if (verb == "drop")
        {
            return await CouchDbHttp.WriteAsync(
                session.Client, HttpMethod.Delete, document + "?rev=" + Uri.EscapeDataString((string)user["_rev"]!), null, cancellationToken).ConfigureAwait(false);
        }

        if (verb == "password")
        {
            user["password"] = arguments[2];
        }
        else
        {
            var roles = user["roles"]?.AsArray().Select(r => (string)r!).ToList() ?? [];
            roles.Remove(arguments[2]!);
            if (verb == "role+")
            {
                roles.Add(arguments[2]!);
            }

            user["roles"] = new JsonArray([.. roles.Select(r => JsonValue.Create(r))]);
        }

        return await CouchDbHttp.WriteAsync(session.Client, HttpMethod.Put, document, user.ToJsonString(), cancellationToken).ConfigureAwait(false);
    }

    protected override Error Failure(Exception exception, bool cancelled) => CouchDbErrors.From(exception, cancelled);

    private static async Task<bool> IsAdminAsync(CouchDbSession session, string name, CancellationToken cancellationToken)
    {
        var listed = await CouchDbHttp.GetAsync(session.Client, Admins, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return false;
        }

        using var document = listed.Value;
        return document.RootElement.TryGetProperty(name, out _);
    }

    private static async Task<Result<Unit>> SecurityAsync(
        CouchDbSession session, bool add, string name, string database, string list, string field, CancellationToken cancellationToken)
    {
        var path = Uri.EscapeDataString(database) + "/_security";
        var read = await CouchDbHttp.GetAsync(session.Client, path, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        using var found = read.Value;
        var security = JsonNode.Parse(found.RootElement.GetRawText())!.AsObject();
        var section = security[list] as JsonObject ?? [];
        var names = section[field]?.AsArray().Select(n => (string)n!).ToList() ?? [];
        names.Remove(name);
        if (add)
        {
            names.Add(name);
        }

        section[field] = new JsonArray([.. names.Select(n => JsonValue.Create(n))]);
        security[list] = section.DeepClone();

        // A database without members is open to everyone, so the last one is not removed here.
        if (!add && list == "members" && (section["names"] as JsonArray)?.Count is null or 0 && (section["roles"] as JsonArray)?.Count is null or 0)
        {
            return ItemEditErrors.Rejected("removing the last member would open the database to everyone.");
        }

        return await CouchDbHttp.WriteAsync(session.Client, HttpMethod.Put, path, security.ToJsonString(), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<Dictionary<string, List<string>>>> UsersAsync(CouchDbSession session, CancellationToken cancellationToken)
    {
        var path = "_users/_all_docs?include_docs=true&startkey=" + Uri.EscapeDataString(JsonSerializer.Serialize(Prefix))
            + "&endkey=" + Uri.EscapeDataString(JsonSerializer.Serialize(Prefix + "￰")) + "&limit=" + MaxPrincipals;
        var read = await CouchDbHttp.GetAsync(session.Client, path, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        using var found = read.Value;
        var users = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var row in found.RootElement.GetProperty("rows").EnumerateArray())
        {
            var user = row.GetProperty("doc");
            if (user.TryGetProperty("name", out var name) && name.GetString() is { } value)
            {
                users[value] = user.TryGetProperty("roles", out var roles) && roles.ValueKind == JsonValueKind.Array
                    ? [.. roles.EnumerateArray().Select(r => r.GetString()!)]
                    : [];
            }
        }

        return users;
    }

    private static async Task<List<(string Database, JsonNode? Security)>> SecuritiesAsync(CouchDbSession session, CancellationToken cancellationToken)
    {
        var all = new List<(string, JsonNode?)>();
        var read = await CouchDbHttp.GetAsync(session.Client, "_all_dbs", cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return all;
        }

        using var names = read.Value;
        foreach (var database in names.RootElement.EnumerateArray().Select(n => n.GetString()!).Where(n => !n.StartsWith('_')).Take(MaxDatabases))
        {
            var security = await CouchDbHttp.GetAsync(session.Client, Uri.EscapeDataString(database) + "/_security", cancellationToken).ConfigureAwait(false);
            if (security.IsSuccess)
            {
                using var document = security.Value;
                all.Add((database, JsonNode.Parse(document.RootElement.GetRawText())));
            }
        }

        return all;
    }

    private static IEnumerable<string> Names(JsonNode? security, string list, string field) =>
        (security?[list]?[field] as JsonArray)?.Select(n => (string)n!) ?? [];
}
