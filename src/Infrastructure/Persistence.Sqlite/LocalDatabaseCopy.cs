using Microsoft.Data.Sqlite;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>Copies the local database by the SQLite backup API, which includes what is still in a write-ahead log.</summary>
public static class LocalDatabaseCopy
{
    /// <summary>Copies <paramref name="sourcePath"/>, which is only read, to <paramref name="targetPath"/>.</summary>
    public static void Copy(string sourcePath, string targetPath) => Copy(sourcePath, targetPath, null);

    /// <summary>Copies an encrypted database into an encrypted one with the same key (ADR-MDA-053); without a key, both are in clear.</summary>
    internal static void Copy(string sourcePath, string targetPath, string? password)
    {
        using var source = Open(sourcePath, SqliteOpenMode.ReadOnly, password);
        KeepToTheUser(targetPath);
        using var destination = Open(targetPath, SqliteOpenMode.ReadWriteCreate, password);
        source.BackupDatabase(destination);
    }

    /// <summary>
    /// On Linux, creates the file or takes it back to its owner alone: a data folder chosen by the user may be open to others, and
    /// the file has the history of SQL. SQLite gives its journals the same permission. On Windows the folder decides.
    /// </summary>
    internal static void KeepToTheUser(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        const UnixFileMode onlyUser = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            using (new FileStream(path, new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.ReadWrite, UnixCreateMode = onlyUser }))
            {
            }

            File.SetUnixFileMode(path, onlyUser);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file of another user, or a disk without permissions: opening the database says whether it can be used.
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode, string? password)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        };
        if (password is not null)
        {
            builder.Password = password;
        }

        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return connection;
    }
}
