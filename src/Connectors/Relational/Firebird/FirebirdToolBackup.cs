using System.Globalization;
using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>Backup and restore by <c>gbak</c>, with the backup file on this computer (ADR-MDA-059).</summary>
internal sealed class FirebirdToolBackup : IToolBackupProvider
{
    public string Family => "firebird";

    // gbak cannot replace a database in use, and the application keeps a session open while the page works.
    public bool CanRestore => false;

    public IReadOnlyList<string> Tools(bool restore) => ["gbak"];

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.RequireTls)
        {
            return ToolArguments.TlsUnsupported; // gbak has no way to demand wire encryption.
        }

        var built = ToolBackupTarget.From(profile, 3050);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var target = built.Value;
        if (target.Database is not { } database)
        {
            return ToolArguments.DatabaseRequired;
        }

        var environment = new Dictionary<string, string>();
        if (target.User is { } user)
        {
            environment["ISC_USER"] = user;
        }

        var server = (tunnel is null ? target.Host : tunnel.Address.ToString()) + "/"
            + (tunnel?.Port ?? target.Port).ToString(CultureInfo.InvariantCulture) + ":" + database;
        List<string> arguments = restore ? ["-rep", path, server] : ["-b", server, path];
        return new ToolBackupScript(Tools(restore), new ToolInvocation(arguments, environment, PasswordVariable: "ISC_PASSWORD"));
    }
}
