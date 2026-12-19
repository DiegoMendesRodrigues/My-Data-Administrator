namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>Location of the local database.</summary>
/// <param name="DatabasePath">Absolute path of the SQLite file.</param>
public sealed record LocalStorageOptions(string DatabasePath)
{
    /// <summary>Connection string for <see cref="DatabasePath"/>.</summary>
    public string ConnectionString => new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate,
        Pooling = false,
        ForeignKeys = true,
    }.ToString();
}
