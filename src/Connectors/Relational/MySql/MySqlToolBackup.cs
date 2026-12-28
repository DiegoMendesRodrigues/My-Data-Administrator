using System.Globalization;
using System.Net;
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

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null)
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
            $"--host={(tunnel is null ? target.Host : tunnel.Address.ToString())}",
            "--port=" + (tunnel?.Port ?? target.Port).ToString(CultureInfo.InvariantCulture),
        ];
        if (target.User is { } user)
        {
            arguments.Add($"--user={user}");
        }

        var mode = profile.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) ?? (profile.RequireTls ? TlsModes.VerifyFull : null);
        // Through a tunnel the program only knows 127.0.0.1, so it cannot check the name of the server.
        if (mode == TlsModes.VerifyFull && profile.Route is not null)
        {
            return ConnectionOptions.VerifyFullUnsupportedThroughTunnel;
        }

        if (mode is not null)
        {
            arguments.AddRange(TlsArguments(mode));
        }

        foreach (var (option, name) in new[] { (TlsOptionKeys.Ca, "--ssl-ca="), (TlsOptionKeys.Certificate, "--ssl-cert="), (TlsOptionKeys.Key, "--ssl-key=") })
        {
            if (profile.ProviderOptions.TryGetValue(option, out var file))
            {
                arguments.Add(name + file);
            }
        }

        var environment = new Dictionary<string, string>();

        // Validation needs the roots in a file.
        var certificates = mode is TlsModes.VerifyCa or TlsModes.VerifyFull && !profile.ProviderOptions.ContainsKey(TlsOptionKeys.Ca) ? "--ssl-ca=" : null;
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

    private string[] TlsArguments(string mode) => (mariaDb, mode) switch
    {
        (true, TlsModes.Disable) => ["--skip-ssl"],
        (true, TlsModes.VerifyFull) => ["--ssl", "--ssl-verify-server-cert"],
        (true, TlsModes.Prefer) => [],
        (true, _) => ["--ssl"],
        (false, TlsModes.Disable) => ["--ssl-mode=DISABLED"],
        (false, TlsModes.Prefer) => ["--ssl-mode=PREFERRED"],
        (false, TlsModes.Require) => ["--ssl-mode=REQUIRED"],
        (false, TlsModes.VerifyCa) => ["--ssl-mode=VERIFY_CA"],
        _ => ["--ssl-mode=VERIFY_IDENTITY"],
    };
}
