using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Encrypts the local database (ADR-MDA-053) before anything opens it. The key is random and lives only in the secret store of the
/// system; a small file beside the database holds its reference. A database in clear is copied, the copy is encrypted and checked, and
/// only then takes its place: an interruption at any point leaves the original. Without a secret store the application goes on with the
/// database in clear and says so. A key that is gone never deletes or recreates the database.
/// </summary>
public sealed partial class LocalDatabaseProtection(
    LocalStorageOptions options,
    LocalDatabaseKey key,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILogger<LocalDatabaseProtection> logger)
{
    /// <summary>The key of an encrypted database does not exist any more.</summary>
    public const string KeyMissingCode = "storage.key_missing";

    private const string ReferenceSuffix = ".keyref";
    private const string WorkingSuffix = ".encrypting";
    private const string PlainMarker = ".plain-";

    private static readonly byte[] PlainHeader = "SQLite format 3\0"u8.ToArray();
    private static readonly string[] SidecarSuffixes = ["", "-wal", "-shm", "-journal"];

    /// <summary>Gets the key and encrypts the database when it is still in clear.</summary>
    public async Task<Result<Unit>> PrepareAsync(CancellationToken cancellationToken)
    {
        var database = options.DatabasePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(database)!);
            Recover(database);
            var exists = File.Exists(database) && new FileInfo(database).Length > 0;
            if (exists && !IsPlain(database))
            {
                return await OpenEncryptedAsync(database, cancellationToken);
            }

            var password = await ObtainKeyAsync(database, cancellationToken);
            if (password is not null && exists && !TryEncrypt(database, password))
            {
                password = null;
            }

            key.Password = password;
            key.IsUnprotected = password is null;
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogFailed(logger, ex);
            return new Error(
                "storage.migration_failed",
                "The local database could not be prepared. It was not changed or recreated; restore a backup or contact support.",
                ErrorCategory.LocalStorage,
                ex.GetType().Name);
        }
    }

    /// <summary>
    /// Puts aside a database whose key is gone, so that the next start creates an empty one. Nothing is deleted: only the explicit
    /// action of the user calls this.
    /// </summary>
    public void SetAside()
    {
        var database = options.DatabasePath;
        var aside = $"{database}.locked-{Stamp()}";
        foreach (var suffix in SidecarSuffixes)
        {
            if (File.Exists(database + suffix))
            {
                File.Move(database + suffix, aside + suffix);
            }
        }

        if (File.Exists(database + ReferenceSuffix))
        {
            File.Move(database + ReferenceSuffix, aside + ReferenceSuffix);
        }
    }

    /// <summary>Removes the copies in clear, once the encrypted database has opened and is up to date.</summary>
    internal static int RemovePlainCopies(string database)
    {
        var folder = Path.GetDirectoryName(database)!;
        var name = Path.GetFileName(database);
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(folder, name + ".*").ToArray())
        {
            var fileName = Path.GetFileName(file);
            var isCopy = fileName.StartsWith(name + PlainMarker, StringComparison.Ordinal) || fileName.EndsWith(".bak", StringComparison.Ordinal);
            if (isCopy && IsPlain(file))
            {
                File.Delete(file);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Whether the file has the header of a database in clear.</summary>
    public static bool IsPlain(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var header = new byte[PlainHeader.Length];
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.AsSpan().SequenceEqual(PlainHeader);
    }

    private async Task<Result<Unit>> OpenEncryptedAsync(string database, CancellationToken cancellationToken)
    {
        var missing = new Error(
            KeyMissingCode,
            "The local database is encrypted and its key was not found in the secret store. The database was not changed.",
            ErrorCategory.LocalStorage);
        if (ReadReference(database) is not { } reference)
        {
            return missing;
        }

        var lease = await secrets.AcquireAsync(reference, cancellationToken);
        if (lease.IsFailure)
        {
            return lease.Error.Code == SecretStoreErrors.NotFound.Code
                ? missing
                : new Error(
                    "storage.key_unavailable",
                    "The local database is encrypted and the secret store of the system is not available. Unlock it and open the application again.",
                    ErrorCategory.Dependency,
                    lease.Error.Code);
        }

        using (lease.Value)
        {
            var password = lease.Value.Value.ToString();
            if (!CanOpen(database, password))
            {
                return missing;
            }

            key.Password = password;
            return Result.Success();
        }
    }

    // The key of a database that is still in clear, or of one to be created: nothing is lost when it cannot be had.
    private async Task<string?> ObtainKeyAsync(string database, CancellationToken cancellationToken)
    {
        if (ReadReference(database) is { } existing)
        {
            var lease = await secrets.AcquireAsync(existing, cancellationToken);
            if (lease.IsSuccess)
            {
                using (lease.Value)
                {
                    return lease.Value.Value.ToString();
                }
            }

            if (lease.Error.Code != SecretStoreErrors.NotFound.Code)
            {
                LogUnprotected(logger, lease.Error.Code);
                return null;
            }
        }

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var stored = await secrets.StoreAsync(password.AsMemory(), cancellationToken);
        if (stored.IsFailure)
        {
            LogUnprotected(logger, stored.Error.Code);
            return null;
        }

        WriteReference(database, stored.Value);

        // A key that cannot be read back would lock the database for ever.
        var read = await secrets.AcquireAsync(stored.Value, cancellationToken);
        if (read.IsFailure)
        {
            LogUnprotected(logger, read.Error.Code);
            return null;
        }

        using (read.Value)
        {
            return read.Value.Value.Span.SequenceEqual(password) ? password : null;
        }
    }

    private bool TryEncrypt(string database, string password)
    {
        var working = database + WorkingSuffix;
        var replaced = false;
        try
        {
            // Leaving the write-ahead log needs the database alone, and puts everything in one file that can be copied.
            if (SetJournalMode(database, null, "DELETE") != "delete")
            {
                LogUnprotected(logger, "database_in_use");
                return false;
            }

            var expected = CountRows(database, null);
            DeleteWithSidecars(working);
            LocalDatabaseCopy.KeepToTheUser(working);
            File.Copy(database, working, overwrite: true);
            LocalDatabaseCopy.KeepToTheUser(working);
            using (var connection = Open(working, null))
            {
                // The key is hexadecimal, made here: nothing to escape, and a pragma takes no parameters.
                Execute(connection, $"PRAGMA rekey = '{password}'");
            }

            if (IsPlain(working) || !CanOpen(working, password) || !CountRows(working, password).SequenceEqual(expected))
            {
                LogUnprotected(logger, "copy_not_verified");
                return false;
            }

            SetJournalMode(working, password, "WAL");
            File.Move(database, $"{database}{PlainMarker}{Stamp()}");
            File.Move(working, database);
            replaced = true;
            LogEncrypted(logger);
            return true;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            LogFailed(logger, ex);
            Recover(database);
            return false;
        }
        finally
        {
            if (!replaced)
            {
                DeleteWithSidecars(working);
                TryRestoreJournal(database);
            }
        }
    }

    // Leftovers of an encryption that stopped in the middle: the original comes back, the copy goes.
    private static void Recover(string database)
    {
        if (!File.Exists(database))
        {
            var folder = Path.GetDirectoryName(database)!;
            var original = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, Path.GetFileName(database) + PlainMarker + "*").Order(StringComparer.Ordinal).LastOrDefault()
                : null;
            if (original is not null)
            {
                File.Move(original, database);
            }
        }

        DeleteWithSidecars(database + WorkingSuffix);
    }

    private static void TryRestoreJournal(string database)
    {
        try
        {
            if (File.Exists(database) && IsPlain(database))
            {
                SetJournalMode(database, null, "WAL");
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // The database works with either journal.
        }
    }

    private static void DeleteWithSidecars(string path)
    {
        foreach (var suffix in SidecarSuffixes)
        {
            File.Delete(path + suffix);
        }
    }

    private static SqliteConnection Open(string path, string? password)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false };
        if (password is not null)
        {
            builder.Password = password;
        }

        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static bool CanOpen(string path, string password)
    {
        try
        {
            using var connection = Open(path, password);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            return command.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Built here: a constant pragma, a table name of the catalog quoted, or the hexadecimal key.
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static string SetJournalMode(string path, string? password, string mode)
    {
        using var connection = Open(path, password);
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // The mode is a constant of this class.
        command.CommandText = $"PRAGMA journal_mode = {mode}";
#pragma warning restore CA2100
        return (string)command.ExecuteScalar()!;
    }

    private static List<(string Table, long Rows)> CountRows(string path, string? password)
    {
        using var connection = Open(path, password);
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var counts = new List<(string, long)>(tables.Count);
        foreach (var table in tables)
        {
            using var command = connection.CreateCommand();
#pragma warning disable CA2100 // A name read from the catalog, quoted as an identifier.
            command.CommandText = $"SELECT count(*) FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
#pragma warning restore CA2100
            counts.Add((table, (long)command.ExecuteScalar()!));
        }

        return counts;
    }

    private static SecretReference? ReadReference(string database)
    {
        var file = database + ReferenceSuffix;
        if (!File.Exists(file))
        {
            return null;
        }

        var parts = File.ReadAllText(file).Trim().Split(':', 2);
        return parts.Length == 2 && SecretKeys.IsValid(parts[1]) ? new SecretReference(parts[0], parts[1]) : null;
    }

    private static void WriteReference(string database, SecretReference reference)
    {
        var file = database + ReferenceSuffix;
        var temporary = file + ".tmp";
        LocalDatabaseCopy.KeepToTheUser(temporary);
        File.WriteAllText(temporary, $"{reference.Provider}:{reference.Key}");
        File.Move(temporary, file, overwrite: true);
    }

    private string Stamp() => timeProvider.GetUtcNow().ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Information, Message = "Local database encrypted")]
    private static partial void LogEncrypted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Local database stays without encryption: {Reason}")]
    private static partial void LogUnprotected(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Local database encryption failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
