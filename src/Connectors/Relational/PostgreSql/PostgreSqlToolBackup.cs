using System.Globalization;
using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Backup by <c>pg_dump</c> (custom format) and restore by <c>pg_restore</c> (ADR-MDA-059).</summary>
internal sealed class PostgreSqlToolBackup : IToolBackupProvider
{
    public string Family => "postgresql";

    public bool CanRestore => true;

    public IReadOnlyList<string> Tools(bool restore) => restore ? ["pg_restore"] : ["pg_dump"];

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var built = ToolBackupTarget.From(profile, PostgreSqlConnectionFactory.DefaultPort);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var target = built.Value;
        var database = target.Database ?? PostgreSqlConnectionFactory.DefaultDatabase;

        // "name=value" or a URI in the database name would be read as a connection string.
        if (database.Contains('=', StringComparison.Ordinal) || database.Contains("://", StringComparison.Ordinal))
        {
            return ToolArguments.InvalidName("database");
        }

        var environment = new Dictionary<string, string>
        {
            ["PGHOST"] = target.Host,
            ["PGPORT"] = target.Port.ToString(CultureInfo.InvariantCulture),
            ["PGDATABASE"] = database,
            ["PGSSLMODE"] = profile.ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) ?? (profile.RequireTls ? "verify-full" : "prefer"),
        };
        if (tunnel is not null)
        {
            // libpq connects to the address and still checks the certificate against PGHOST.
            environment["PGHOSTADDR"] = tunnel.Address.ToString();
            environment["PGPORT"] = tunnel.Port.ToString(CultureInfo.InvariantCulture);
        }

        var certificates = environment["PGSSLMODE"].StartsWith("verify-", StringComparison.Ordinal) ? "PGSSLROOTCERT" : null; // The Windows build has no roots of its own.
        foreach (var (option, variable) in new[] { (TlsOptionKeys.Ca, "PGSSLROOTCERT"), (TlsOptionKeys.Certificate, "PGSSLCERT"), (TlsOptionKeys.Key, "PGSSLKEY") })
        {
            if (profile.ProviderOptions.TryGetValue(option, out var file))
            {
                environment[variable] = file;
                certificates = option == TlsOptionKeys.Ca ? null : certificates;
            }
        }

        if (target.User is { } user)
        {
            environment["PGUSER"] = user;
        }

        if (restore)
        {
            ToolInvocation run = new(
                ["--exit-on-error", "--single-transaction", "--clean", "--if-exists", "--no-password", $"--dbname={database}", path],
                environment, PasswordVariable: "PGPASSWORD", CertificatesVariable: certificates);
            return new ToolBackupScript(Tools(true), run);
        }

        var dump = new ToolInvocation(["--format=custom", $"--file={path}", "--no-password"], environment, PasswordVariable: "PGPASSWORD", CertificatesVariable: certificates);
        return new ToolBackupScript(Tools(false), dump);
    }
}
