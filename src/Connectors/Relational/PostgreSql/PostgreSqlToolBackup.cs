using System.Globalization;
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

    public Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path)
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
            ["PGSSLMODE"] = profile.RequireTls ? "verify-full" : "prefer",
        };
        if (profile.RequireTls)
        {
            environment["PGSSLROOTCERT"] = "system"; // libpq 16; an older one reads it as a missing file and fails.
        }

        if (target.User is { } user)
        {
            environment["PGUSER"] = user;
        }

        if (restore)
        {
            ToolInvocation run = new(
                ["--exit-on-error", "--single-transaction", "--clean", "--if-exists", "--no-password", $"--dbname={database}", path],
                environment, PasswordVariable: "PGPASSWORD");
            return new ToolBackupScript(Tools(true), run);
        }

        var dump = new ToolInvocation(["--format=custom", $"--file={path}", "--no-password"], environment, PasswordVariable: "PGPASSWORD");
        return new ToolBackupScript(Tools(false), dump);
    }
}
