using Microsoft.Data.Sqlite;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>
/// The key of the local database while the application runs (ADR-MDA-053). It stays in memory: never in a file, a log or an option
/// object that could be printed.
/// </summary>
public sealed class LocalDatabaseKey
{
    /// <summary>The key; null while the database is not encrypted.</summary>
    internal string? Password { get; set; }

    /// <summary>Whether the database is encrypted.</summary>
    public bool IsProtected => Password is not null;

    /// <summary>Whether the protection ran and could not encrypt the database, which the user has to be told.</summary>
    public bool IsUnprotected { get; internal set; }

    /// <summary>Connection string of the local database, with the key when there is one.</summary>
    internal string ConnectionString(LocalStorageOptions options)
    {
        if (Password is null)
        {
            return options.ConnectionString;
        }

        return new SqliteConnectionStringBuilder(options.ConnectionString) { Password = Password }.ToString();
    }

    /// <summary>Never reveals the key.</summary>
    public override string ToString() => "LocalDatabaseKey(***)";
}
