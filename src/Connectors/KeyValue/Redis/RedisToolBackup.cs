using System.Globalization;
using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Snapshot (RDB) by <c>redis-cli</c> or <c>valkey-cli</c>; the connector is read only, so there is no restore (ADR-MDA-059).</summary>
internal sealed class RedisToolBackup(bool valkey) : IToolBackupProvider
{
    public string Family => valkey ? "valkey" : "redis";

    public bool CanRestore => false;

    public IReadOnlyList<string> Tools(bool restore) => valkey ? ["valkey-cli", "redis-cli"] : ["redis-cli"];

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (restore)
        {
            return Error.Unsupported("backup.restore_unsupported", "This connector is read only; restore with the database's own programs.");
        }

        // The first server of the list: a snapshot is of one server.
        var first = profile.Endpoint.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (first.Length == 0 || !HostAddress.TryParse(first[0], 6379, out var host, out var port) || !ToolArguments.IsSafe(host))
        {
            return ToolArguments.InvalidName("server address");
        }

        var user = string.IsNullOrWhiteSpace(profile.UserName) ? null : profile.UserName.Trim();
        if (!ToolArguments.IsSafe(user))
        {
            return ToolArguments.InvalidName("user name");
        }

        List<string> arguments = ["-h", tunnel is null ? host : tunnel.Address.ToString(), "-p", (tunnel?.Port ?? port).ToString(CultureInfo.InvariantCulture)];
        if (user is not null)
        {
            arguments.AddRange(["--user", user]);
        }

        if (profile.RequireTls)
        {
            arguments.Add("--tls");
            if (tunnel is not null)
            {
                arguments.AddRange(["--sni", host]);
            }
        }

        foreach (var (option, name) in new[] { (TlsOptionKeys.Ca, "--cacert"), (TlsOptionKeys.Certificate, "--cert"), (TlsOptionKeys.Key, "--key") })
        {
            if (profile.ProviderOptions.TryGetValue(option, out var file))
            {
                arguments.AddRange([name, file]);
            }
        }

        arguments.AddRange(["--rdb", path]);
        return new ToolBackupScript(Tools(false), new ToolInvocation(arguments, new Dictionary<string, string>(), PasswordVariable: "REDISCLI_AUTH"));
    }
}
