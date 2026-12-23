using System.Data.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>
/// Reads the structure of one MySQL or MariaDB database from <c>information_schema</c> (RF-MDA-040, ADR-MDA-025): the
/// database of the filter or, without one, the current database of the session. In these servers a schema is a database, so
/// the tables carry no schema name and the model stays portable between databases of the same server. The indexes that the
/// server creates for a foreign key are not read as indexes. Views and routines are not read.
/// </summary>
internal sealed class MySqlFamilySchemaReader(MySqlFamilyProvider provider) : AdoNetSchemaReader(provider)
{
    private const string Scope = "COALESCE(@schema, DATABASE())";

    private const string TablesSql = $"""
        SELECT TABLE_NAME FROM information_schema.TABLES
        WHERE TABLE_SCHEMA = {Scope} AND TABLE_TYPE IN ('BASE TABLE', 'SYSTEM VERSIONED') ORDER BY TABLE_NAME
        """;

    private const string ColumnsSql = $"""
        SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_DEFAULT, EXTRA, DATA_TYPE, GENERATION_EXPRESSION
        FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = {Scope} ORDER BY TABLE_NAME, ORDINAL_POSITION
        """;

    // What MODIFY COLUMN would drop, since the column is written again from what the model holds.
    private const string ColumnExtrasSql = $"""
        SELECT c.TABLE_NAME, c.COLUMN_NAME FROM information_schema.COLUMNS c
        JOIN information_schema.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
        WHERE c.TABLE_SCHEMA = {Scope} AND (c.COLUMN_COMMENT <> '' OR (c.COLLATION_NAME IS NOT NULL AND c.COLLATION_NAME <> t.TABLE_COLLATION)
              OR LOWER(c.EXTRA) LIKE '%on update%' OR LOWER(c.EXTRA) LIKE '%invisible%')
        """;

    private const string KeysSql = $"""
        SELECT tc.TABLE_NAME, tc.CONSTRAINT_NAME, tc.CONSTRAINT_TYPE, k.ORDINAL_POSITION, k.COLUMN_NAME,
               k.REFERENCED_TABLE_SCHEMA, k.REFERENCED_TABLE_NAME, k.REFERENCED_COLUMN_NAME, rc.DELETE_RULE, rc.UPDATE_RULE
        FROM information_schema.TABLE_CONSTRAINTS tc
        JOIN information_schema.KEY_COLUMN_USAGE k
          ON k.CONSTRAINT_SCHEMA = tc.CONSTRAINT_SCHEMA AND k.TABLE_NAME = tc.TABLE_NAME AND k.CONSTRAINT_NAME = tc.CONSTRAINT_NAME
        LEFT JOIN information_schema.REFERENTIAL_CONSTRAINTS rc
          ON rc.CONSTRAINT_SCHEMA = tc.CONSTRAINT_SCHEMA AND rc.TABLE_NAME = tc.TABLE_NAME AND rc.CONSTRAINT_NAME = tc.CONSTRAINT_NAME
        WHERE tc.TABLE_SCHEMA = {Scope} AND tc.CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY')
        ORDER BY tc.TABLE_NAME, tc.CONSTRAINT_NAME, k.ORDINAL_POSITION
        """;

    private const string ChecksSql = $"""
        SELECT tc.TABLE_NAME, cc.CONSTRAINT_NAME, cc.CHECK_CLAUSE
        FROM information_schema.CHECK_CONSTRAINTS cc
        JOIN information_schema.TABLE_CONSTRAINTS tc
          ON tc.CONSTRAINT_SCHEMA = cc.CONSTRAINT_SCHEMA AND tc.CONSTRAINT_NAME = cc.CONSTRAINT_NAME AND tc.CONSTRAINT_TYPE = 'CHECK'
        WHERE cc.CONSTRAINT_SCHEMA = {Scope} ORDER BY tc.TABLE_NAME, cc.CONSTRAINT_NAME
        """;

    private const string IndexesSql = $"""
        SELECT TABLE_NAME, INDEX_NAME, NON_UNIQUE, SEQ_IN_INDEX, COLUMN_NAME, SUB_PART
        FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = {Scope} AND INDEX_NAME <> 'PRIMARY' ORDER BY TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX
        """;

    private static readonly HashSet<string> NumericTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "tinyint", "smallint", "mediumint", "int", "integer", "bigint", "decimal", "numeric", "float", "double", "real", "bit",
    };

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var args = new Dictionary<string, object?> { ["schema"] = schema };
        var warnings = new List<SchemaWarning>();
        // A MariaDB server reached through the MySQL connector answers like MariaDB, so the server says what it is.
        var mariaDb = provider.DialectId == MariaDbConnector.Id || connection.ServerVersion.Contains("MariaDB", StringComparison.OrdinalIgnoreCase);
        var names = await QueryAsync(connection, transaction, TablesSql, args, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, args,
            r => (Table: r.GetString(0), Column: r.GetString(1), Type: r.GetString(2), Nullable: r.GetString(3) == "YES", Default: Text(r, 4), Extra: Text(r, 5) ?? string.Empty,
                DataType: r.GetString(6), Generated: Text(r, 7)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var keyRows = (await QueryAsync(connection, transaction, KeysSql, args,
            r => (Table: r.GetString(0), Name: r.GetString(1), Kind: r.GetString(2), Column: r.GetString(4), RefTable: Text(r, 6), RefColumn: Text(r, 7), OnDelete: Text(r, 8), OnUpdate: Text(r, 9)),
            cancellationToken).ConfigureAwait(false)).ToLookup(k => k.Table);
        var indexRows = (await QueryAsync(connection, transaction, IndexesSql, args,
            r => (Table: r.GetString(0), Name: r.GetString(1), Unique: Int(r, 2) == 0, Column: Text(r, 4), Prefix: r.IsDBNull(5) ? (int?)null : Int(r, 5)),
            cancellationToken).ConfigureAwait(false)).ToLookup(i => i.Table);

        ILookup<string, (string Table, string Name, string Expression)> checks;
        try
        {
            checks = (await QueryAsync(connection, transaction, ChecksSql, args,
                r => (Table: r.GetString(0), Name: r.GetString(1), Expression: r.GetString(2)),
                cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        }
        catch (DbException)
        {
            checks = Enumerable.Empty<(string Table, string Name, string Expression)>().ToLookup(c => c.Table);
            warnings.Add(new("schema.checks_not_read", "This server version does not list check constraints; they were not read.", null));
        }

        var extras = await QueryAsync(connection, transaction, ColumnExtrasSql, args, r => $"{r.GetString(0)}.{r.GetString(1)}", cancellationToken).ConfigureAwait(false);
        warnings.AddRange(extras.Select(e => new SchemaWarning("schema.column_extra", "The column has attributes (comment, collation or generation) that altering it would lose.", e)));

        var tables = new List<SchemaTable>();
        foreach (var table in names)
        {
            var tableColumns = new List<SchemaColumn>();
            foreach (var c in columns[table])
            {
                if (c.Generated is { Length: > 0 })
                {
                    warnings.Add(new("schema.computed_column", "A generated column is read as an ordinary column, without its expression.", $"{table}.{c.Column}"));
                }

                var portable = SchemaTypes.Map(c.Type);
                tableColumns.Add(new SchemaColumn(c.Column, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, c.Nullable,
                    DefaultOf(c.Default, c.Extra, c.DataType, mariaDb), c.Extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase)));
            }

            SchemaKey? primary = null;
            var uniques = new List<SchemaKey>();
            var foreignKeys = new List<SchemaForeignKey>();
            foreach (var group in keyRows[table].GroupBy(k => (k.Name, k.Kind)))
            {
                var first = group.First();
                var cols = group.Select(g => g.Column).ToArray();
                switch (group.Key.Kind)
                {
                    case "PRIMARY KEY":
                        primary = new SchemaKey(group.Key.Name, cols);
                        break;
                    case "UNIQUE":
                        uniques.Add(new SchemaKey(group.Key.Name, cols));
                        break;
                    default:
                        foreignKeys.Add(new SchemaForeignKey(group.Key.Name, cols, null, first.RefTable ?? string.Empty, group.Select(g => g.RefColumn ?? string.Empty).ToArray(),
                            first.OnDelete ?? "NO ACTION", first.OnUpdate ?? "NO ACTION"));
                        break;
                }
            }

            // A unique constraint is backed by an index of the same name, and a foreign key may be backed by one the server created.
            var hidden = uniques.Select(u => u.Name).Concat(foreignKeys.Select(f => f.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var indexes = new List<SchemaIndex>();
            foreach (var group in indexRows[table].GroupBy(i => i.Name).Where(g => !hidden.Contains(g.Key)))
            {
                if (group.Any(g => g.Column is null))
                {
                    warnings.Add(new("schema.index_expression", "An index on an expression was left out.", $"{table}.{group.Key}"));
                    continue;
                }

                if (group.Any(g => g.Prefix is not null))
                {
                    warnings.Add(new("schema.index_prefix", "A prefix index is read without its prefix length.", $"{table}.{group.Key}"));
                }

                indexes.Add(new SchemaIndex(group.Key, group.Select(g => g.Column!).ToArray(), group.First().Unique));
            }

            tables.Add(new SchemaTable(null, table, tableColumns, primary, uniques, foreignKeys, indexes,
                [.. checks[table].Select(c => new SchemaCheck(c.Name, c.Expression))]));
        }

        return new SchemaSnapshot(provider.DialectId, connection.ServerVersion, schema ?? connection.Database, tables, warnings);
    }

    /// <summary>
    /// MySQL 8 returns a string default without quotes and an expression default flagged <c>DEFAULT_GENERATED</c>; MariaDB returns
    /// the literal as written (quoted) and the text <c>NULL</c> for no default.
    /// </summary>
    internal static string? DefaultOf(string? value, string extra, string dataType, bool mariaDb)
    {
        if (value is null || (mariaDb && value == "NULL"))
        {
            return null;
        }

        if (mariaDb || extra.Contains("DEFAULT_GENERATED", StringComparison.OrdinalIgnoreCase) || NumericTypes.Contains(dataType))
        {
            return value;
        }

        return "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
