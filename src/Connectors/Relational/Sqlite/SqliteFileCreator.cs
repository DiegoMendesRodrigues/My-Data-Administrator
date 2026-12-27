using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>Writes an empty SQLite database (ADR-MDA-092).</summary>
internal sealed class SqliteFileCreator : ILocalDatabaseCreator
{
    public string Extension => ".db";

    public Task<Result<Unit>> CreateAsync(string path, CancellationToken cancellationToken) => Task.Run<Result<Unit>>(
        () =>
        {
            try
            {
                var settings = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
                using var connection = new SqliteConnection(settings.ConnectionString);
                connection.Open();

                // Without a write the file stays empty; VACUUM writes the header of a database.
                using var command = connection.CreateCommand();
                command.CommandText = "VACUUM";
                command.ExecuteNonQuery();
                return Unit.Value;
            }
            catch (SqliteException ex)
            {
                return Error.Conflict("sqlite.create_failed", ex.Message);
            }
        },
        cancellationToken);
}
