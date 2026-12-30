using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Local users of Couchbase over <c>/settings/rbac</c> (ADR-MDA-104). The roles are the ones of the server, written
/// <c>role[bucket]</c> when they take a bucket. A managed service that manages users elsewhere (Capella) refuses these requests.
/// </summary>
internal sealed class CouchbaseAccessEditor : DirectAccessControl<CouchbaseSession>
{
    private const string Users = "settings/rbac/users/local";

    public override AccessFeatures Features { get; } = new(
        [], new Dictionary<string, IReadOnlyList<string>>(), TransactionalChanges: false,
        Scopes: [PrincipalScopes.User, PrincipalScopes.DatabaseRole], AdminOption: false);

    protected override Result<IReadOnlyList<AccessStep>> Plan(AccessChange change)
    {
        var name = change.Principal;
        if (change.Scope == PrincipalScopes.DatabaseRole)
        {
            return Unsupported("Couchbase roles are those of the server.");
        }

        return change.Kind switch
        {
            AccessChangeKind.CreatePrincipal => change.Password is { } password
                ? One($"PUT {Users}/{name} password=******** roles=", "create", name, password.Value)
                : PasswordRequired,
            AccessChangeKind.SetPassword when change.Password is { } renewed => One($"PATCH {Users}/{name} password=********", "password", name, renewed.Value),
            AccessChangeKind.DropPrincipal => One($"DELETE {Users}/{name}", "drop", name),
            AccessChangeKind.GrantRole when change.Role is { } role && !role.Contains(',') => One($"PUT {Users}/{name} roles+={role}", "role+", name, role),
            AccessChangeKind.RevokeRole when change.Role is { } taken => One($"PUT {Users}/{name} roles-={taken}", "role-", name, taken),
            _ => Unsupported("Couchbase gives privileges through its roles."),
        };
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> PrincipalsAsync(
        CouchbaseSession session, CancellationToken cancellationToken)
    {
        var users = await UsersAsync(session, cancellationToken).ConfigureAwait(false);
        if (users.IsFailure)
        {
            return users.Error!;
        }

        string? current = null;
        var mine = await CouchbaseHttp.GetAsync(session.Management, "whoami", cancellationToken).ConfigureAwait(false);
        if (mine.IsSuccess)
        {
            using var document = mine.Value;
            current = Text(document.RootElement, "id");
        }

        var rows = users.Value.Select(u => Principal(u.Key, false, superuser: u.Value.Contains("admin"), isCurrent: u.Key == current)).ToList();
        var buckets = new List<string>();
        var listed = await CouchbaseHttp.GetAsync(session.Management, "pools/default/buckets", cancellationToken).ConfigureAwait(false);
        if (listed.IsSuccess)
        {
            using var document = listed.Value;
            buckets.AddRange(document.RootElement.EnumerateArray().Select(b => Text(b, "name")!));
        }

        var available = await CouchbaseHttp.GetAsync(session.Management, "settings/rbac/roles", cancellationToken).ConfigureAwait(false);
        if (available.IsFailure)
        {
            return available.Error!;
        }

        var roles = new SortedSet<string>(users.Value.Values.SelectMany(r => r), StringComparer.Ordinal);
        using (var document = available.Value)
        {
            foreach (var role in document.RootElement.EnumerateArray())
            {
                var id = Text(role, "role")!;
                if (role.TryGetProperty("bucket_name", out _))
                {
                    roles.UnionWith(buckets.Select(b => $"{id}[{b}]"));
                }
                else
                {
                    roles.Add(id);
                }
            }
        }

        // The roles are not listed in the tree, but they can be given.
        rows.AddRange(roles.Select(r => Principal(r, true, isSystem: true)));
        return rows;
    }

    protected override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MembershipsAsync(
        CouchbaseSession session, CancellationToken cancellationToken)
    {
        var users = await UsersAsync(session, cancellationToken).ConfigureAwait(false);
        return users.IsFailure
            ? users.Error!
            : users.Value.SelectMany(u => u.Value.Select(r => Membership(r, u.Key))).ToList();
    }

    protected override Task<Result<IReadOnlyList<Dictionary<string, object?>>>> GrantsAsync(
        CouchbaseSession session, string principal, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<Dictionary<string, object?>>>.Success([]));

    protected override async Task<Result<Unit>> ApplyAsync(CouchbaseSession session, string?[] arguments, CancellationToken cancellationToken)
    {
        var (verb, name) = (arguments[0]!, arguments[1]!);
        var path = Users + "/" + Uri.EscapeDataString(name);
        switch (verb)
        {
            case "create":
                // PUT replaces a user, password and roles included: only a clear "not found" lets it go.
                var existing = await CouchbaseHttp.GetAsync(session.Management, path, cancellationToken).ConfigureAwait(false);
                if (existing.IsSuccess)
                {
                    existing.Value.Dispose();
                    return AlreadyExists;
                }

                if (existing.Error!.Code != "couchbase.not_found")
                {
                    return existing.Error;
                }

                return await CouchbaseHttp.WriteAsync(
                    session.Management, HttpMethod.Put, path, [new("password", arguments[2]!), new("roles", string.Empty)], cancellationToken).ConfigureAwait(false);
            case "password":
                return await CouchbaseHttp.WriteAsync(
                    session.Management, HttpMethod.Patch, path, [new("password", arguments[2]!)], cancellationToken).ConfigureAwait(false);
            case "drop":
                return await CouchbaseHttp.WriteAsync(session.Management, HttpMethod.Delete, path, null, cancellationToken).ConfigureAwait(false);
        }

        // PUT replaces the user, so what it has of its own is read and sent back with the change.
        var read = await CouchbaseHttp.GetAsync(session.Management, path, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        using var found = read.Value;
        var roles = Roles(found.RootElement, ownOnly: true);
        roles.Remove(arguments[2]!);
        if (verb == "role+")
        {
            roles.Add(arguments[2]!);
        }

        var form = new List<KeyValuePair<string, string>> { new("roles", string.Join(',', roles)) };
        if (Text(found.RootElement, "name") is { } full)
        {
            form.Add(new("name", full));
        }

        if (found.RootElement.TryGetProperty("groups", out var groups) && groups.GetArrayLength() > 0)
        {
            form.Add(new("groups", string.Join(',', groups.EnumerateArray().Select(g => g.GetString()))));
        }

        return await CouchbaseHttp.WriteAsync(session.Management, HttpMethod.Put, path, form, cancellationToken).ConfigureAwait(false);
    }

    protected override Error Failure(Exception exception, bool cancelled) => CouchbaseErrors.From(exception, cancelled);

    private static async Task<Result<Dictionary<string, List<string>>>> UsersAsync(CouchbaseSession session, CancellationToken cancellationToken)
    {
        var read = await CouchbaseHttp.GetAsync(session.Management, Users, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        using var found = read.Value;
        return found.RootElement.EnumerateArray().Take(MaxPrincipals)
            .ToDictionary(u => Text(u, "id")!, u => Roles(u, ownOnly: false), StringComparer.Ordinal);
    }

    // A role that comes from a group has no "user" origin and cannot be taken from the user.
    private static List<string> Roles(JsonElement user, bool ownOnly)
    {
        var roles = new List<string>();
        foreach (var role in user.GetProperty("roles").EnumerateArray())
        {
            if (ownOnly && role.TryGetProperty("origins", out var origins)
                && !origins.EnumerateArray().Any(o => Text(o, "type") == "user"))
            {
                continue;
            }

            var target = string.Join(':', new[] { "bucket_name", "scope_name", "collection_name" }
                .Select(n => Text(role, n)).Where(v => v is not null and not "*"));
            var id = Text(role, "role")!;
            roles.Add(target.Length == 0 ? id : $"{id}[{target}]");
        }

        return roles;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
