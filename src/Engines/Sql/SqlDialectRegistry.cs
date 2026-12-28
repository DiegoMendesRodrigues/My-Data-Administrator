using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Connector ID to dialect, by string, so this engine does not reference the connector projects. A test
/// over the real host fails when a registered connector has no entry (explicit <c>ansi</c> counts).
/// </summary>
internal sealed class SqlDialectRegistry : ISqlDialectRegistry
{
    private static readonly SqlDialectInfo Ansi = new(SqlDialectIds.Ansi, "ANSI SQL");

    private static readonly SqlDialectInfo[] All =
    [
        Ansi,
        new(SqlDialectIds.TSql, "Transact-SQL"),
        new(SqlDialectIds.PgSql, "PostgreSQL"),
        new(SqlDialectIds.MySql, "MySQL"),
        new(SqlDialectIds.MariaDb, "MariaDB"),
        new(SqlDialectIds.Sqlite, "SQLite"),
        new(SqlDialectIds.DuckDb, "DuckDB"),
        new(SqlDialectIds.Oracle, "Oracle (SQL, PL/SQL)"),
        new(SqlDialectIds.Firebird, "Firebird (SQL, PSQL)"),
        new(SqlDialectIds.Db2, "IBM Db2 (SQL, SQL PL)"),
        new(SqlDialectIds.MongoDb, "MongoDB (JSON)"),
        new(SqlDialectIds.Redis, "Redis (JSON)"),
    ];

    private static readonly Dictionary<string, string> ConnectorDialects = new(StringComparer.Ordinal)
    {
        ["sqlserver"] = SqlDialectIds.TSql,
        ["postgresql"] = SqlDialectIds.PgSql,
        ["mysql"] = SqlDialectIds.MySql,
        ["mariadb"] = SqlDialectIds.MariaDb,
        ["sqlite"] = SqlDialectIds.Sqlite,
        ["duckdb"] = SqlDialectIds.DuckDb,
        ["oracle"] = SqlDialectIds.Oracle,
        ["firebird"] = SqlDialectIds.Firebird,
        ["odbc"] = SqlDialectIds.Ansi,
        ["db2"] = SqlDialectIds.Db2,
        ["couchdb"] = SqlDialectIds.MongoDb,
        ["couchbase"] = SqlDialectIds.Ansi,
        ["dynamodb"] = SqlDialectIds.Ansi,
        ["cosmosdb"] = SqlDialectIds.Ansi,
        ["cassandra"] = SqlDialectIds.Ansi,
        ["mongodb"] = SqlDialectIds.MongoDb,
        ["redis"] = SqlDialectIds.Redis,
        ["valkey"] = SqlDialectIds.Redis,
        ["aurora-postgresql"] = SqlDialectIds.PgSql,
        ["alloydb"] = SqlDialectIds.PgSql,
        ["aurora-dsql"] = SqlDialectIds.PgSql,
        ["cloudsql-postgresql"] = SqlDialectIds.PgSql,
        ["aurora-mysql"] = SqlDialectIds.MySql,
        ["cloudsql-mysql"] = SqlDialectIds.MySql,
        ["singlestore"] = SqlDialectIds.MySql,
        ["azure-sql"] = SqlDialectIds.TSql,
        ["azure-sql-mi"] = SqlDialectIds.TSql,
        ["cloudsql-sqlserver"] = SqlDialectIds.TSql,
        ["ferretdb"] = SqlDialectIds.MongoDb,
    };

    public IReadOnlyList<SqlDialectInfo> Dialects => All;

    public SqlDialectInfo Resolve(string connectorId) =>
        ConnectorDialects.TryGetValue(connectorId, out var id)
            ? All.First(d => d.Id == id)
            : All.FirstOrDefault(d => d.Id == connectorId) ?? Ansi;

    public bool IsMapped(string connectorId) => ConnectorDialects.ContainsKey(connectorId);
}
