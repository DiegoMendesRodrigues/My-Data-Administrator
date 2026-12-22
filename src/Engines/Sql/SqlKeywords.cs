using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Words offered by completion: a common core plus a few per dialect. Not a reserved-word list.</summary>
internal static class SqlKeywords
{
    private static readonly string[] Core =
    [
        "ALTER", "AND", "AS", "ASC", "BEGIN", "BETWEEN", "BY", "CASE", "CAST", "COMMIT", "CREATE", "CROSS", "DELETE",
        "DESC", "DISTINCT", "DROP", "ELSE", "END", "EXCEPT", "EXISTS", "FROM", "FULL", "GROUP", "HAVING", "IN",
        "INDEX", "INNER", "INSERT", "INTERSECT", "INTO", "IS", "JOIN", "LEFT", "LIKE", "LIMIT", "NOT", "NULL", "OFFSET",
        "ON", "OR", "ORDER", "OUTER", "RIGHT", "ROLLBACK", "SELECT", "SET", "TABLE", "THEN", "UNION", "UPDATE", "USING",
        "VALUES", "VIEW", "WHEN", "WHERE", "WITH",
    ];

    private static readonly Dictionary<string, string[]> Extra = new(StringComparer.Ordinal)
    {
        [SqlDialectIds.TSql] = ["EXEC", "GO", "IDENTITY", "MERGE", "OUTPUT", "PROCEDURE", "TOP", "TRUNCATE", "USE"],
        [SqlDialectIds.PgSql] = ["ANALYZE", "COPY", "EXPLAIN", "ILIKE", "RETURNING", "TRUNCATE", "VACUUM"],
        [SqlDialectIds.MySql] = ["DESCRIBE", "EXPLAIN", "SHOW", "TRUNCATE", "USE"],
        [SqlDialectIds.MariaDb] = ["DESCRIBE", "EXPLAIN", "SHOW", "TRUNCATE", "USE"],
        [SqlDialectIds.Sqlite] = ["ATTACH", "EXPLAIN", "GLOB", "PRAGMA", "REPLACE", "VACUUM"],
        [SqlDialectIds.Oracle] = ["CONNECT", "DECLARE", "DUAL", "FETCH", "FIRST", "MINUS", "MERGE", "PRIOR", "PURGE", "ROWNUM", "SEQUENCE", "SYNONYM", "TRUNCATE"],
        [SqlDialectIds.Firebird] = ["DECLARE", "EXECUTE", "FIRST", "GENERATOR", "RECREATE", "RETURNING", "ROWS", "SKIP", "SUSPEND"],
        [SqlDialectIds.Db2] = ["DECLARE", "FETCH", "FIRST", "MERGE", "RENAME", "SYSIBM", "TRUNCATE", "VALUES", "WITH"],
        [SqlDialectIds.DuckDb] = ["ATTACH", "COPY", "DESCRIBE", "EXPLAIN", "PIVOT", "QUALIFY", "SUMMARIZE", "UNPIVOT"],
    };

    /// <summary>The words offered for a dialect.</summary>
    public static IEnumerable<string> For(string dialectId) =>
        Extra.TryGetValue(dialectId, out var extra) ? Core.Concat(extra) : Core;
}
