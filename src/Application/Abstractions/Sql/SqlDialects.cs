namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>Identifiers of the SQL dialects (EFT §25: one per priority connector, <c>ansi</c> for the rest).</summary>
public static class SqlDialectIds
{
    /// <summary>Conservative standard SQL; used by connectors without their own dialect.</summary>
    public const string Ansi = "ansi";

    /// <summary>Transact-SQL (SQL Server).</summary>
    public const string TSql = "tsql";

    /// <summary>PostgreSQL.</summary>
    public const string PgSql = "pgsql";

    /// <summary>MySQL.</summary>
    public const string MySql = "mysql";

    /// <summary>MariaDB.</summary>
    public const string MariaDb = "mariadb";

    /// <summary>SQLite.</summary>
    public const string Sqlite = "sqlite";

    /// <summary>DuckDB.</summary>
    public const string DuckDb = "duckdb";

    /// <summary>Oracle Database (SQL and PL/SQL).</summary>
    public const string Oracle = "oracle";

    /// <summary>Firebird (SQL and PSQL).</summary>
    public const string Firebird = "firebird";

    /// <summary>IBM Db2 (SQL and SQL PL).</summary>
    public const string Db2 = "db2";

    /// <summary>MongoDB: the JSON read command of ADR-MDA-023, not SQL.</summary>
    public const string MongoDb = "mongodb";

    /// <summary>Redis: the JSON read command of ADR-MDA-024, not SQL.</summary>
    public const string Redis = "redis";
}

/// <summary>A SQL dialect as the interface sees it.</summary>
/// <param name="Id">One of <see cref="SqlDialectIds"/>.</param>
/// <param name="DisplayName">Name shown to the user.</param>
public sealed record SqlDialectInfo(string Id, string DisplayName);

/// <summary>Maps connectors to SQL dialects without referencing the connectors.</summary>
public interface ISqlDialectRegistry
{
    /// <summary>The dialects, <c>ansi</c> included.</summary>
    IReadOnlyList<SqlDialectInfo> Dialects { get; }

    /// <summary>The dialect of a connector, or <c>ansi</c> when the connector has none. A dialect ID resolves to itself.</summary>
    SqlDialectInfo Resolve(string connectorId);

    /// <summary>Whether the connector is mapped explicitly (to <c>ansi</c> too), so a new connector without a dialect can be caught by a test.</summary>
    bool IsMapped(string connectorId);
}
