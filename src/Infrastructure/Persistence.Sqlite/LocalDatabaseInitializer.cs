using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Applies pending migrations at startup (DADS §14.4): backs up an existing database first,
/// never deletes or recreates it, and reports failure so startup can stop safely.
/// </summary>
public sealed partial class LocalDatabaseInitializer(
    MdaDbContext db,
    LocalStorageOptions options,
    LocalDatabaseKey key,
    TimeProvider timeProvider,
    ILogger<LocalDatabaseInitializer> logger)
{
    /// <summary>Creates or upgrades the local database.</summary>
    public async Task<Result<Unit>> InitializeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var directory = Path.GetDirectoryName(options.DatabasePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            LocalDatabaseCopy.KeepToTheUser(options.DatabasePath);

            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
            if (pending.Length == 0)
            {
                RemovePlainCopies();
                return Result.Success();
            }

            if (File.Exists(options.DatabasePath) && new FileInfo(options.DatabasePath).Length > 0)
            {
                var backup = BackUp();
                LogBackedUp(logger, backup);
            }

            await db.Database.MigrateAsync(cancellationToken);
            LogMigrated(logger, pending.Length, pending[^1]);
            RemovePlainCopies();
            return Result.Success();
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogFailed(logger, ex);
            return new Error(
                "storage.migration_failed",
                "The local database could not be prepared. It was not changed or recreated; restore a backup or contact support.",
                ErrorCategory.LocalStorage,
                ex.GetType().Name);
        }
    }

    private string BackUp()
    {
        var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var target = $"{options.DatabasePath}.{stamp}.bak";

        LocalDatabaseCopy.Copy(options.DatabasePath, target, key.Password);
        return target;
    }

    // Only after the encrypted database opened and is up to date (ADR-MDA-053).
    private void RemovePlainCopies()
    {
        if (key.IsProtected && LocalDatabaseProtection.RemovePlainCopies(options.DatabasePath) is > 0 and var removed)
        {
            LogRemovedPlain(logger, removed);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} local database copies without encryption")]
    private static partial void LogRemovedPlain(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Local database backed up to {BackupPath} before migration")]
    private static partial void LogBackedUp(ILogger logger, string backupPath);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied {Count} local database migration(s); now at {Migration}")]
    private static partial void LogMigrated(ILogger logger, int count, string migration);

    [LoggerMessage(Level = LogLevel.Error, Message = "Local database migration failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
