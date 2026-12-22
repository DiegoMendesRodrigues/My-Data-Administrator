using Microsoft.Data.Sqlite;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>Copies the local database by the SQLite backup API, which includes what is still in a write-ahead log.</summary>
public static class LocalDatabaseCopy
{
    /// <summary>Copies <paramref name="sourcePath"/>, which is only read, to <paramref name="targetPath"/>.</summary>
    public static void Copy(string sourcePath, string targetPath)
    {
        using var source = Open(sourcePath, SqliteOpenMode.ReadOnly);
        using var destination = Open(targetPath, SqliteOpenMode.ReadWriteCreate);
        source.BackupDatabase(destination);
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }
}
