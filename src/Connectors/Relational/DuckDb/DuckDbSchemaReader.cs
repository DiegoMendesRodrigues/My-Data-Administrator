using System.Data.Common;
using System.Text.Json;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Reads the structure of the current DuckDB database from its catalog functions (RF-MDA-040, ADR-MDA-025): tables with
/// columns, primary and unique keys, foreign keys, check constraints and indexes. DuckDB has no identity column (a sequence
/// default is kept as the default) and no referential actions beyond NO ACTION. Views, macros and sequences are not read.
/// </summary>
internal sealed class DuckDbSchemaReader(DuckDbProvider provider) : AdoNetSchemaReader(provider)
{
    private const string Scope = "database_name = current_database() AND schema_name NOT IN ('information_schema', 'pg_catalog') AND ($schema IS NULL OR schema_name = $schema)";

    private const string TablesSql = $"""
        SELECT schema_name, table_name FROM duckdb_tables() WHERE NOT internal AND NOT temporary AND {Scope} ORDER BY schema_name, table_name
        """;

    private const string ColumnsSql = $"""
        SELECT schema_name, table_name, column_name, data_type, is_nullable, column_default
        FROM duckdb_columns() WHERE NOT internal AND {Scope} ORDER BY schema_name, table_name, column_index
        """;

    private const string ConstraintsSql = $"""
        SELECT schema_name, table_name, constraint_type, to_json(constraint_column_names), expression, referenced_table, to_json(referenced_column_names)
        FROM duckdb_constraints() WHERE constraint_type IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY', 'CHECK') AND {Scope}
        ORDER BY schema_name, table_name, constraint_index
        """;

    private const string IndexesSql = $"""
        SELECT schema_name, table_name, index_name, is_unique, sql FROM duckdb_indexes() WHERE {Scope} ORDER BY schema_name, table_name, index_name
        """;

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var args = new Dictionary<string, object?> { ["schema"] = schema };
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, args, r => (Schema: r.GetString(0), Name: r.GetString(1)), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Column: r.GetString(2), Type: r.GetString(3), Nullable: Flag(r, 4), Default: Text(r, 5)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));
        var constraints = (await QueryAsync(connection, transaction, ConstraintsSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Kind: r.GetString(2), Columns: List(Text(r, 3)), Expression: Text(r, 4), RefTable: Text(r, 5), RefColumns: List(Text(r, 6))),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));
        var indexes = (await QueryAsync(connection, transaction, IndexesSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Unique: Flag(r, 3), Sql: Text(r, 4)),
            cancellationToken).ConfigureAwait(false)).ToLookup(i => (i.Schema, i.Table));

        var tables = new List<SchemaTable>();
        foreach (var (schemaName, table) in names)
        {
            var key = (schemaName, table);
            var tableColumns = columns[key].Select(c =>
            {
                var portable = SchemaTypes.Map(c.Type);
                return new SchemaColumn(c.Column, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, c.Nullable, c.Default, false);
            }).ToArray();

            SchemaKey? primary = null;
            var uniques = new List<SchemaKey>();
            var foreignKeys = new List<SchemaForeignKey>();
            var checks = new List<SchemaCheck>();
            foreach (var c in constraints[key])
            {
                switch (c.Kind)
                {
                    case "PRIMARY KEY":
                        primary = new SchemaKey(null, c.Columns);
                        break;
                    case "UNIQUE":
                        uniques.Add(new SchemaKey(null, c.Columns));
                        break;
                    case "FOREIGN KEY":
                        foreignKeys.Add(new SchemaForeignKey(null, c.Columns, schemaName, c.RefTable ?? string.Empty, c.RefColumns, "NO ACTION", "NO ACTION"));
                        break;
                    default:
                        checks.Add(new SchemaCheck(null, c.Expression ?? string.Empty));
                        break;
                }
            }

            var tableIndexes = new List<SchemaIndex>();
            foreach (var i in indexes[key])
            {
                var cols = IndexColumns(i.Sql);
                if (cols.Count == 0)
                {
                    warnings.Add(new("schema.index_expression", "The columns of this index could not be read.", $"{schemaName}.{table}.{i.Name}"));
                    continue;
                }

                tableIndexes.Add(new SchemaIndex(i.Name, cols, i.Unique));
            }

            tables.Add(new SchemaTable(schemaName, table, tableColumns, primary, uniques, foreignKeys, tableIndexes, checks));
        }

        return new SchemaSnapshot(DuckDbConnector.Id, connection.ServerVersion, connection.Database, tables, warnings);
    }

    private static string[] List(string? json) => json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

    /// <summary>The column list of <c>CREATE [UNIQUE] INDEX name ON table (a, "b c")</c>; empty when it is not a plain column list.</summary>
    internal static List<string> IndexColumns(string? sql)
    {
        var result = new List<string>();
        if (sql is null)
        {
            return result;
        }

        var close = sql.LastIndexOf(')');
        var open = close < 0 ? -1 : sql.LastIndexOf('(', close);
        if (open < 0)
        {
            return result;
        }

        foreach (var part in sql[(open + 1)..close].Split(','))
        {
            var name = part.Trim();
            if (name.Length > 1 && name[0] == '"' && name[^1] == '"')
            {
                result.Add(name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal));
            }
            else if (name.Length > 0 && name.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
            {
                result.Add(name);
            }
            else
            {
                return [];
            }
        }

        return result;
    }
}
