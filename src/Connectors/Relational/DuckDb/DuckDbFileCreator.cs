using System.Data.Common;
using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>Writes an empty DuckDB database (ADR-MDA-092).</summary>
internal sealed class DuckDbFileCreator : ILocalDatabaseCreator
{
    public string Extension => ".duckdb";

    public Task<Result<Unit>> CreateAsync(string path, CancellationToken cancellationToken) => Task.Run<Result<Unit>>(
        () =>
        {
            try
            {
                var settings = new DuckDBConnectionStringBuilder { DataSource = path };
                using var connection = new DuckDBConnection(settings.ConnectionString);
                connection.Open();
                return Unit.Value;
            }
            catch (DbException ex)
            {
                return Error.Conflict("duckdb.create_failed", ex.Message);
            }
        },
        cancellationToken);
}
