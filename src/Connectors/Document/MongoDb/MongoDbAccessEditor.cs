using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Users and roles of MongoDB and FerretDB (ADR-MDA-104). A principal is written <c>database.name</c>. FerretDB has no roles of
/// its own here. A managed service that manages users elsewhere (Atlas) refuses these commands.
/// </summary>
internal sealed class MongoDbAccessEditor(bool roles) : DirectAccessControl<MongoDbSession>
{
    private const int MaxDatabases = 100;

    private static readonly string[] DatabaseRoles = ["read", "readWrite", "dbAdmin", "dbOwner", "userAdmin"];

    public override AccessFeatures Features { get; } = new(
        [], new Dictionary<string, IReadOnlyList<string>>(), TransactionalChanges: false,
        Scopes: [PrincipalScopes.User, PrincipalScopes.DatabaseRole], AdminOption: false, Roles: roles);

    protected override Result<IReadOnlyList<AccessStep>> Plan(AccessChange change)
    {
        var (database, name) = Split(change.Principal);
        var isRole = change.Scope == PrincipalScopes.DatabaseRole;
        if (isRole && !roles)
        {
            return Unsupported("FerretDB has no roles.");
        }

        // The server is asked for the principal by the same name after it is created.
        if (change.Kind == AccessChangeKind.CreatePrincipal && !change.Principal.Contains('.', StringComparison.Ordinal))
        {
            return Error.Validation("access.name_invalid", "Write the name as database.name, for example admin.ana.");
        }

        var kind = isRole ? "role" : "user";
        switch (change.Kind)
        {
            case AccessChangeKind.CreatePrincipal:
                if (isRole)
                {
                    return Command(database, $"createRole {name}", new BsonDocument { ["createRole"] = name, ["privileges"] = new BsonArray(), ["roles"] = new BsonArray() });
                }

                return change.Password is { } password
                    ? Command(database, $"createUser {name}, pwd: ********", new BsonDocument { ["createUser"] = name, ["pwd"] = password.Value, ["roles"] = new BsonArray() })
                    : PasswordRequired;
            case AccessChangeKind.DropPrincipal:
                return Command(database, $"drop {kind} {name}", new BsonDocument(isRole ? "dropRole" : "dropUser", name));
            case AccessChangeKind.SetPassword when !isRole && change.Password is { } renewed:
                return Command(database, $"updateUser {name}, pwd: ********", new BsonDocument { ["updateUser"] = name, ["pwd"] = renewed.Value });
            case AccessChangeKind.GrantRole or AccessChangeKind.RevokeRole when change.Role is { } role && roles:
                var verb = (change.Kind == AccessChangeKind.GrantRole ? "grantRolesTo" : "revokeRolesFrom") + (isRole ? "Role" : "User");
                var (roleDatabase, roleName) = Split(role);
                return Command(database, $"{verb} {name}: {roleDatabase}.{roleName}", new BsonDocument
                {
                    [verb] = name,
                    ["roles"] = new BsonArray { new BsonDocument { ["role"] = roleName, ["db"] = roleDatabase } },
                });
            default:
                return Unsupported("MongoDB gives privileges through roles; this change is not made here.");
        }
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(
        MongoDbSession session, CancellationToken cancellationToken)
    {
        var status = await RunAsync(session, "admin", new BsonDocument("connectionStatus", 1), cancellationToken).ConfigureAwait(false);
        var current = status["authInfo"]["authenticatedUsers"].AsBsonArray
            .Select(u => u["db"].AsString + "." + u["user"].AsString).ToHashSet(StringComparer.Ordinal);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var user in await UsersAsync(session, cancellationToken).ConfigureAwait(false))
        {
            var id = Id(user, "user");
            var superuser = user["roles"].AsBsonArray.Any(r => r["role"].AsString == "root");
            rows.Add(Principal(id, false, superuser: superuser, isCurrent: current.Contains(id)));
        }

        if (roles)
        {
            foreach (var database in await DatabasesAsync(session, cancellationToken).ConfigureAwait(false))
            {
                var listed = await RunAsync(session, database, new BsonDocument("rolesInfo", 1), cancellationToken).ConfigureAwait(false);
                rows.AddRange(listed["roles"].AsBsonArray.Select(r => Principal(Id(r, "role"), true)));

                // The built-in roles are not listed in the tree, but they can be given.
                var builtIn = database == "admin" ? [.. DatabaseRoles, "clusterAdmin", "clusterMonitor", "backup", "restore", "readWriteAnyDatabase", "readAnyDatabase", "root"] : DatabaseRoles;
                rows.AddRange(builtIn.Select(r => Principal(database + "." + r, true, isSystem: true)));
            }
        }

        return rows.Take(MaxPrincipals).ToList();
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(
        MongoDbSession session, CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        if (!roles)
        {
            return rows;
        }

        foreach (var user in await UsersAsync(session, cancellationToken).ConfigureAwait(false))
        {
            rows.AddRange(user["roles"].AsBsonArray.Select(r => Membership(Id(r, "role"), Id(user, "user"))));
        }

        foreach (var database in await DatabasesAsync(session, cancellationToken).ConfigureAwait(false))
        {
            var listed = await RunAsync(session, database, new BsonDocument("rolesInfo", 1), cancellationToken).ConfigureAwait(false);
            foreach (var role in listed["roles"].AsBsonArray)
            {
                rows.AddRange(role["roles"].AsBsonArray.Select(r => Membership(Id(r, "role"), Id(role, "role"))));
            }
        }

        return rows;
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        MongoDbSession session, string principal, CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        if (!roles)
        {
            return rows;
        }

        var (database, name) = Split(principal);
        foreach (var (command, field, key) in new[] { ("usersInfo", "user", "users"), ("rolesInfo", "role", "roles") })
        {
            var info = await RunAsync(session, database, new BsonDocument
            {
                [command] = new BsonDocument { [field] = name, ["db"] = database },
                ["showPrivileges"] = true,
            }, cancellationToken).ConfigureAwait(false);
            foreach (var found in info[key].AsBsonArray.Select(f => f.AsBsonDocument))
            {
                var direct = command == "rolesInfo" ? found.GetValue("privileges", new BsonArray()).AsBsonArray : [];
                var own = direct.Select(p => p.ToJson()).ToHashSet(StringComparer.Ordinal);
                foreach (var privilege in found.GetValue("inheritedPrivileges", new BsonArray()).AsBsonArray)
                {
                    var resource = privilege["resource"].AsBsonDocument;
                    var cluster = resource.Contains("cluster");
                    var from = resource.GetValue("db", string.Empty).ToString();
                    var collection = resource.GetValue("collection", string.Empty).ToString();
                    var grantee = own.Contains(privilege.ToJson()) ? principal : "roles";
                    rows.AddRange(privilege["actions"].AsBsonArray.Select(a => Grant(
                        cluster ? "cluster" : string.IsNullOrEmpty(collection) ? "database" : "collection",
                        cluster || string.IsNullOrEmpty(collection) ? null : from,
                        cluster ? "*" : string.IsNullOrEmpty(collection) ? from : collection,
                        a.AsString,
                        grantee)));
                }
            }
        }

        return rows.Take(IAccessControlProvider.MaxPrivileges + 1).ToList();
    }

    protected override async Task<Result<Unit>> ApplyAsync(MongoDbSession session, string?[] arguments, CancellationToken cancellationToken)
    {
        var command = BsonDocument.Parse(arguments[1]);
        try
        {
            await session.Client.GetDatabase(arguments[0]).RunCommandAsync<BsonDocument>(command, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (MongoCommandException ex)
        {
            return ItemEditErrors.Rejected(ErrorText.Limit(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    protected override Error Failure(Exception exception, bool cancelled) => MongoDbErrors.From(exception, cancelled);

    /// <summary><c>database.name</c>; a name without a database belongs to <c>admin</c>. A database name has no dot.</summary>
    internal static (string Database, string Name) Split(string principal)
    {
        var dot = principal.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 && dot < principal.Length - 1 ? (principal[..dot], principal[(dot + 1)..]) : ("admin", principal);
    }

    private static Result<IReadOnlyList<AccessStep>> Command(string database, string masked, BsonDocument command) =>
        One($"{database}: {masked}", database, command.ToJson());

    private static string Id(BsonValue principal, string field) => principal["db"].AsString + "." + principal[field].AsString;

    private static Task<BsonDocument> RunAsync(MongoDbSession session, string database, BsonDocument command, CancellationToken cancellationToken) =>
        session.Client.GetDatabase(database).RunCommandAsync<BsonDocument>(command, cancellationToken: cancellationToken);

    private static async Task<List<BsonDocument>> UsersAsync(MongoDbSession session, CancellationToken cancellationToken)
    {
        var listed = await RunAsync(session, "admin", new BsonDocument("usersInfo", new BsonDocument("forAllDBs", true)), cancellationToken).ConfigureAwait(false);
        return [.. listed["users"].AsBsonArray.Select(u => u.AsBsonDocument)];
    }

    private static async Task<List<string>> DatabasesAsync(MongoDbSession session, CancellationToken cancellationToken)
    {
        using var cursor = await session.Client.ListDatabaseNamesAsync(cancellationToken).ConfigureAwait(false);
        var names = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. names.Where(n => n is not ("local" or "config")).Append("admin").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MaxDatabases)];
    }
}
