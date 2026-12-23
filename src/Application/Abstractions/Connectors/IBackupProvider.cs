using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>The commands of one backup or restore: setup, the main command, an optional check and the cleanup.</summary>
/// <param name="Before">Commands sent first.</param>
/// <param name="Main">The backup or restore itself.</param>
/// <param name="Verify">A check of the result (for a backup, that the file can be restored), or <c>null</c>.</param>
/// <param name="After">Commands sent at the end, always, even when something failed.</param>
public sealed record BackupScript(IReadOnlyList<DatabaseCommand> Before, DatabaseCommand Main, DatabaseCommand? Verify, IReadOnlyList<DatabaseCommand> After)
{
    /// <summary>All the commands in the order they run, for the preview.</summary>
    public IEnumerable<DatabaseCommand> All => [.. Before, Main, .. (Verify is null ? [] : new[] { Verify }), .. After];
}

/// <summary>
/// Backup and restore with the server's own commands (RF-MDA-054, ADR-MDA-046). The connector only builds the text; the use case
/// confirms, runs and audits it. Executables of the user (<c>pg_dump</c>, <c>mysqldump</c>) are not part of this port.
/// </summary>
public interface IBackupProvider
{
    /// <summary>Whether the path names a place on the server's machine (SQL Server) and not on this computer.</summary>
    bool PathIsOnServer { get; }

    /// <summary>The same for one session, when the connector reaches both a local file and a server (DuckDB).</summary>
    bool PathIsOnServerOf(IDatabaseSession session) => PathIsOnServer;

    /// <summary>Whether the path names a folder (DuckDB) and not a file.</summary>
    bool PathIsFolder => false;

    /// <summary>Whether there is a restore (SQLite restores by replacing the file, which a session cannot do).</summary>
    bool CanRestore => true;

    /// <summary>A read that returns the name of the current database in the column <c>database_name</c>, or <c>null</c> when the backup does not need it.</summary>
    DatabaseCommand? BuildCurrentDatabaseCommand();

    /// <summary>The backup of the current database to <paramref name="path"/>; fails on a path the dialect cannot take.</summary>
    Result<BackupScript> BuildBackup(string? databaseName, string path);

    /// <summary>The restore of <paramref name="path"/> over the current database; <c>Unsupported</c> when the server cannot do it from a session.</summary>
    Result<BackupScript> BuildRestore(string? databaseName, string path);
}
