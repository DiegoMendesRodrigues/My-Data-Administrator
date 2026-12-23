using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>Backup by <c>mysqldump</c> or <c>mariadb-dump</c> and restore by the matching client (ADR-MDA-059).</summary>
internal sealed class MySqlToolBackup(bool mariaDb) : IToolBackupProvider
{
    public string Family => mariaDb ? "mariadb" : "mysql";

    public bool CanRestore => true;

    public IReadOnlyList<string> Tools(bool restore) => (mariaDb, restore) switch
    {
        (true, false) => ["mariadb-dump", "mysqldump"],
        (true, true) => ["mariadb", "mysql"],
        (false, false) => ["mysqldump"],
        _ => ["mysql"],
    };

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Authentication is AuthenticationKind.Token or AuthenticationKind.ExternalIdentity)
        {
            return ToolArguments.AuthenticationUnsupported;
        }

        var built = ToolBackupTarget.From(profile, (int)MySqlFamilyConnectionFactory.DefaultPort);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var target = built.Value;
        if (target.Database is not { } database)
        {
            return ToolArguments.DatabaseRequired;
        }

        List<string> arguments =
        [
            "--protocol=TCP",
            $"--host={target.Host}",
            "--port=" + target.Port.ToString(CultureInfo.InvariantCulture),
        ];
        if (target.User is { } user)
        {
            arguments.Add($"--user={user}");
        }

        if (profile.RequireTls)
        {
            arguments.AddRange(mariaDb ? ["--ssl", "--ssl-verify-server-cert"] : ["--ssl-mode=VERIFY_IDENTITY"]);
        }

        var environment = new Dictionary<string, string>();
        var certificates = profile.RequireTls ? "--ssl-ca=" : null; // VERIFY_IDENTITY needs the roots in a file.
        if (restore)
        {
            // The dump is a script: without these the client would also obey commands such as \! found in the file.
            // --one-database is not used: the client then skips everything until a USE, which these dumps do not have. A file
            // that switches or creates a database is refused instead.
            arguments.Add(mariaDb ? "--sandbox" : "--binary-mode");
            arguments.Add($"--database={database}");
            return new ToolBackupScript(
                Tools(true), new ToolInvocation(arguments, environment, SecretFile: ToolSecretFile.MySqlOptions, InputFile: path, CertificatesOption: certificates),
                RejectedLineStarts: ["USE ", "CREATE DATABASE", "DROP DATABASE"]);
        }

        // "loose-": mariadb-dump does not know column-statistics, and a MySQL dump of a MariaDB server needs it off.
        arguments.AddRange(["--single-transaction", "--routines", "--triggers", "--events", "--hex-blob", "--no-tablespaces", "--loose-column-statistics=0"]);
        arguments.Add($"--result-file={path}");
        arguments.Add(database);
        return new ToolBackupScript(
            Tools(false), new ToolInvocation(arguments, environment, SecretFile: ToolSecretFile.MySqlOptions, CertificatesOption: certificates), ExpectedEnding: "-- Dump completed");
    }
}
