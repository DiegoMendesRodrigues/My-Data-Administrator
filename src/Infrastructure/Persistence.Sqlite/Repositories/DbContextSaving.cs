using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>Saves the pending changes and turns a refusal of SQLite into a result.</summary>
internal static class DbContextSaving
{
    private const int ConstraintViolation = 19;

    /// <summary>
    /// Saves; when SQLite refuses, forgets the pending changes, so they do not come back in the next save, and returns
    /// <c>storage.write_failed</c>, or <paramref name="onConstraint"/> when a constraint failed.
    /// </summary>
    public static async Task<Result<Unit>> TrySaveAsync(
        this MdaDbContext db, string failureMessage, CancellationToken cancellationToken, Error? onConstraint = null)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return onConstraint is not null && sqlite.SqliteErrorCode == ConstraintViolation
                ? onConstraint
                : new Error("storage.write_failed", failureMessage, ErrorCategory.LocalStorage, $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }
}
