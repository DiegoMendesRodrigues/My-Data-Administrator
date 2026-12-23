using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Which server's backup commands a <see cref="RelationalBackupProvider"/> writes.</summary>
public enum BackupFlavor
{
    /// <summary><c>BACKUP DATABASE</c> and <c>RESTORE DATABASE</c> to a file on the server.</summary>
    SqlServer,

    /// <summary><c>VACUUM INTO</c> a new file; a restore is replacing the file, which a session cannot do.</summary>
    Sqlite,

    /// <summary><c>EXPORT DATABASE</c> and <c>IMPORT DATABASE</c> to a folder.</summary>
    DuckDb,
}

/// <summary>Backup and restore commands of SQL Server, SQLite and DuckDB (ADR-MDA-046).</summary>
/// <param name="flavor">Which commands to write.</param>
/// <param name="isRemote">Whether a session talks to a server, where the connector also opens local files.</param>
public sealed class RelationalBackupProvider(BackupFlavor flavor, Func<IDatabaseSession, bool>? isRemote = null) : IBackupProvider
{
    /// <inheritdoc />
    public bool PathIsFolder => flavor == BackupFlavor.DuckDb;

    /// <inheritdoc />
    public bool CanRestore => flavor != BackupFlavor.Sqlite;

    private const int MaxPathLength = 1_000;

    /// <inheritdoc />
    public bool PathIsOnServer => flavor == BackupFlavor.SqlServer;

    /// <inheritdoc />
    public bool PathIsOnServerOf(IDatabaseSession session) => PathIsOnServer || isRemote?.Invoke(session) == true;

    /// <inheritdoc />
    public DatabaseCommand? BuildCurrentDatabaseCommand() =>
        flavor == BackupFlavor.SqlServer ? Command("SELECT DB_NAME() AS database_name", readOnly: true) : null;

    /// <inheritdoc />
    public Result<BackupScript> BuildBackup(string? databaseName, string path)
    {
        var literal = Literal(path);
        if (literal.IsFailure)
        {
            return literal.Error!;
        }

        switch (flavor)
        {
            case BackupFlavor.SqlServer:
                var name = Bracket(databaseName);
                if (name.IsFailure)
                {
                    return name.Error!;
                }

                // COPY_ONLY: a backup made by hand must not change the chain of the regular backups.
                return new BackupScript(
                    [],
                    Command($"BACKUP DATABASE {name.Value} TO DISK = N{literal.Value} WITH COPY_ONLY, INIT, CHECKSUM"),
                    Command($"RESTORE VERIFYONLY FROM DISK = N{literal.Value} WITH CHECKSUM"),
                    []);
            case BackupFlavor.Sqlite:
                return new BackupScript([], Command($"VACUUM INTO {literal.Value}"), null, []);
            default:
                return new BackupScript([], Command($"EXPORT DATABASE {literal.Value} (FORMAT PARQUET)"), null, []);
        }
    }

    /// <inheritdoc />
    public Result<BackupScript> BuildRestore(string? databaseName, string path)
    {
        var literal = Literal(path);
        if (literal.IsFailure)
        {
            return literal.Error!;
        }

        switch (flavor)
        {
            case BackupFlavor.SqlServer:
                var name = Bracket(databaseName);
                if (name.IsFailure)
                {
                    return name.Error!;
                }

                // Exclusive access is needed: the other connections are cut, and the database always goes back to multi-user.
                return new BackupScript(
                    [Command("USE master"), Command($"ALTER DATABASE {name.Value} SET SINGLE_USER WITH ROLLBACK IMMEDIATE")],
                    Command($"RESTORE DATABASE {name.Value} FROM DISK = N{literal.Value} WITH REPLACE, CHECKSUM"),
                    null,
                    [Command($"ALTER DATABASE {name.Value} SET MULTI_USER")]);
            case BackupFlavor.Sqlite:
                return Error.Unsupported("backup.restore_unsupported", "SQLite is restored by closing the connection and replacing the database file with the backup copy.");
            default:
                return new BackupScript([], Command($"IMPORT DATABASE {literal.Value}"), null, []);
        }
    }

    private static Result<string> Literal(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > MaxPathLength || path.Any(char.IsControl))
        {
            return Error.Validation("backup.path_invalid", "Give a path with up to 1000 characters and no control characters.");
        }

        return "'" + path.Replace("'", "''", StringComparison.Ordinal) + "'";
    }

    private static Result<string> Bracket(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl))
        {
            return Error.Validation("backup.database_unknown", "The current database could not be determined.");
        }

        return "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    private static DatabaseCommand Command(string text, bool readOnly = false) => new(text, new Dictionary<string, object?>(), null, readOnly);
}
