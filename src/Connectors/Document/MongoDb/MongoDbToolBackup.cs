using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>Backup by <c>mongodump</c> into an archive file; the connector is read only, so there is no restore (ADR-MDA-059).</summary>
internal sealed class MongoDbToolBackup : IToolBackupProvider
{
    public string Family => "mongodb";

    public bool CanRestore => false;

    public IReadOnlyList<string> Tools(bool restore) => ["mongodump"];

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (restore)
        {
            return Error.Unsupported("backup.restore_unsupported", "This connector is read only; restore with the database's own programs.");
        }

        // mongodump would follow the members of the set around the proxy, and connect directly.
        if (profile.Route is not null)
        {
            return Error.Unsupported("backup.route_unsupported", "mongodump cannot use the tunnel or proxy of this connection.");
        }

        var endpoint = MongoDbConnectionFactory.AsAtlasAddress(profile.Endpoint.Trim());
        var isUri = endpoint.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase)
            || endpoint.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase);
        var user = string.IsNullOrWhiteSpace(profile.UserName) ? null : profile.UserName.Trim();
        var database = string.IsNullOrWhiteSpace(profile.DatabaseOrCatalog) ? null : profile.DatabaseOrCatalog.Trim();

        // The connector refuses credentials in the address; the program gets the same rule.
        if (endpoint.Length == 0 || endpoint.Contains('@', StringComparison.Ordinal) || !ToolArguments.IsSafe(endpoint))
        {
            return ToolArguments.InvalidName("server address");
        }

        if (!ToolArguments.IsSafe(user) || !ToolArguments.IsSafe(database))
        {
            return ToolArguments.InvalidName("user name or database");
        }

        // An option of the address may ask for TLS but never weaken what the profile requires.
        if (profile.RequireTls && endpoint.Contains("insecure", StringComparison.OrdinalIgnoreCase))
        {
            return ToolArguments.TlsUnsupported;
        }

        List<string> arguments = isUri ? [$"--uri={endpoint}"] : [$"--host={endpoint}"];
        if (profile.RequireTls)
        {
            arguments.Add("--ssl");
        }

        // The tools want the client certificate and key in one file, and no temporary copy of the key is made.
        if (profile.ProviderOptions.ContainsKey(TlsOptionKeys.Certificate))
        {
            return ToolArguments.TlsUnsupported;
        }

        if (profile.ProviderOptions.TryGetValue(TlsOptionKeys.Ca, out var ca))
        {
            arguments.Add($"--sslCAFile={ca}");
        }

        if (database is not null)
        {
            arguments.Add($"--db={database}");
        }

        if (user is not null)
        {
            arguments.Add($"--username={user}");
            arguments.Add("--authenticationDatabase=admin");
        }

        arguments.Add($"--archive={path}");
        var file = user is null ? ToolSecretFile.None : ToolSecretFile.MongoConfig;
        return new ToolBackupScript(Tools(false), new ToolInvocation(arguments, new Dictionary<string, string>(), SecretFile: file));
    }
}
