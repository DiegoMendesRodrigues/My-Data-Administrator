using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// Reads the structure of a PostgreSQL database from <c>pg_catalog</c> (RF-MDA-040, ADR-MDA-025): ordinary and
/// partitioned tables with their columns, primary, unique, foreign and check constraints and the indexes that
/// do not back a constraint. Views, routines and sequences are not read.
/// </summary>
internal sealed class PostgreSqlSchemaReader(PostgreSqlProvider provider) : ISchemaReader
{
    private const string UserTables = """
        c.relkind IN ('r', 'p')
        AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
        AND n.nspname NOT LIKE 'pg\_temp\_%' AND n.nspname NOT LIKE 'pg\_toast\_temp\_%'
        """;

    private const string TablesSql = """
        SELECT n.nspname, c.relname FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE {0}
        ORDER BY n.nspname, c.relname
        """;

    private const string ColumnsSql = """
        SELECT n.nspname, c.relname, a.attname, pg_catalog.format_type(a.atttypid, a.atttypmod), NOT a.attnotnull,
               pg_catalog.pg_get_expr(d.adbin, d.adrelid), a.attidentity::text
        FROM pg_catalog.pg_attribute a
        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
        WHERE a.attnum > 0 AND NOT a.attisdropped AND {0}
        ORDER BY n.nspname, c.relname, a.attnum
        """;

    // Generated columns and columns with a collation of their own: altering them would lose what the model does not hold.
    private const string ColumnExtrasSql = """
        SELECT n.nspname, c.relname, a.attname
        FROM pg_catalog.pg_attribute a
        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        JOIN pg_catalog.pg_type y ON y.oid = a.atttypid
        WHERE a.attnum > 0 AND NOT a.attisdropped AND (a.attgenerated <> '' OR a.attcollation <> y.typcollation) AND {0}
        """;

    private const string ConstraintsSql = """
        SELECT n.nspname, c.relname, co.conname, co.contype::text,
               ARRAY(SELECT a.attname::text FROM unnest(co.conkey) WITH ORDINALITY k(attnum, ord)
                     JOIN pg_catalog.pg_attribute a ON a.attrelid = co.conrelid AND a.attnum = k.attnum ORDER BY k.ord),
               rn.nspname, rc.relname,
               ARRAY(SELECT a.attname::text FROM unnest(co.confkey) WITH ORDINALITY k(attnum, ord)
                     JOIN pg_catalog.pg_attribute a ON a.attrelid = co.confrelid AND a.attnum = k.attnum ORDER BY k.ord),
               co.confdeltype::text, co.confupdtype::text, pg_catalog.pg_get_constraintdef(co.oid)
        FROM pg_catalog.pg_constraint co
        JOIN pg_catalog.pg_class c ON c.oid = co.conrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN pg_catalog.pg_class rc ON rc.oid = co.confrelid
        LEFT JOIN pg_catalog.pg_namespace rn ON rn.oid = rc.relnamespace
        WHERE co.contype IN ('p', 'u', 'f', 'c') AND {0}
        ORDER BY n.nspname, c.relname, co.conname
        """;

    private const string IndexesSql = """
        SELECT n.nspname, c.relname, ic.relname, i.indisunique,
               ARRAY(SELECT pg_catalog.pg_get_indexdef(i.indexrelid, k.ord::int, true) FROM generate_series(1, i.indnkeyatts::int) AS k(ord)),
               i.indpred IS NOT NULL, i.indexprs IS NOT NULL
        FROM pg_catalog.pg_index i
        JOIN pg_catalog.pg_class c ON c.oid = i.indrelid
        JOIN pg_catalog.pg_class ic ON ic.oid = i.indexrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE NOT i.indisprimary AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_constraint co WHERE co.conindid = i.indexrelid) AND {0}
        ORDER BY n.nspname, c.relname, ic.relname
        """;

    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken)
    {
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, provider))
        {
            return Task.FromResult<Result<SchemaSnapshot>>(provider.SessionMismatch);
        }

        return adoNet.RunAsync(
            (connection, transaction, token) => ReadAsync(connection, transaction, schema, token),
            cancellationToken);
    }

    private static string Filter(string? schema) => schema is null ? UserTables : UserTables + " AND n.nspname = @schema";

    private static async Task<List<T>> QueryAsync<T>(
        DbConnection connection, DbTransaction? transaction, string sql, string? schema, Func<DbDataReader, T> read, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = string.Format(System.Globalization.CultureInfo.InvariantCulture, sql, Filter(schema));
        if (schema is not null)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "schema";
            parameter.Value = schema;
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static string? Nullable(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static string ReferentialAction(string code) => code switch
    {
        "c" => "CASCADE",
        "n" => "SET NULL",
        "d" => "SET DEFAULT",
        "r" => "RESTRICT",
        _ => "NO ACTION",
    };

    private async Task<Result<SchemaSnapshot>> ReadAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, schema, r => (Schema: r.GetString(0), Name: r.GetString(1)), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, schema,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Column: r.GetString(2), Type: r.GetString(3), Nullable: r.GetBoolean(4), Default: Nullable(r, 5), Identity: r.GetString(6)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));
        var constraints = (await QueryAsync(connection, transaction, ConstraintsSql, schema,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Kind: r.GetString(3), Columns: r.GetFieldValue<string[]>(4),
                RefSchema: Nullable(r, 5), RefTable: Nullable(r, 6), RefColumns: r.GetFieldValue<string[]>(7), OnDelete: r.GetString(8), OnUpdate: r.GetString(9), Definition: r.GetString(10)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));
        var indexes = (await QueryAsync(connection, transaction, IndexesSql, schema,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Unique: r.GetBoolean(3), Columns: r.GetFieldValue<string[]>(4), Partial: r.GetBoolean(5), Expression: r.GetBoolean(6)),
            cancellationToken).ConfigureAwait(false)).ToLookup(i => (i.Schema, i.Table));

        try
        {
            var extras = await QueryAsync(connection, transaction, ColumnExtrasSql, schema, r => $"{r.GetString(0)}.{r.GetString(1)}.{r.GetString(2)}", cancellationToken).ConfigureAwait(false);
            warnings.AddRange(extras.Select(e => new SchemaWarning("schema.column_extra", "The column has attributes (comment, collation or generation) that altering it would lose.", e)));
        }
        catch (System.Data.Common.DbException) when (transaction is null)
        {
            // A compatible server without these catalog columns.
        }

        var tables = new List<SchemaTable>();
        foreach (var (schemaName, table) in names)
        {
            var key = (schemaName, table);
            var tableColumns = columns[key].Select(c =>
            {
                var portable = SchemaTypes.Map(c.Type);
                var serial = c.Default is not null && c.Default.StartsWith("nextval(", StringComparison.OrdinalIgnoreCase);
                return new SchemaColumn(c.Column, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, c.Nullable,
                    serial ? null : c.Default, serial || c.Identity is "a" or "d");
            }).ToArray();

            SchemaKey? primary = null;
            var uniques = new List<SchemaKey>();
            var foreignKeys = new List<SchemaForeignKey>();
            var checks = new List<SchemaCheck>();
            foreach (var c in constraints[key])
            {
                switch (c.Kind)
                {
                    case "p":
                        primary = new SchemaKey(c.Name, c.Columns);
                        break;
                    case "u":
                        uniques.Add(new SchemaKey(c.Name, c.Columns));
                        break;
                    case "f":
                        foreignKeys.Add(new SchemaForeignKey(c.Name, c.Columns, c.RefSchema, c.RefTable ?? string.Empty, c.RefColumns, ReferentialAction(c.OnDelete), ReferentialAction(c.OnUpdate)));
                        break;
                    default:
                        checks.Add(new SchemaCheck(c.Name, c.Definition.StartsWith("CHECK ", StringComparison.OrdinalIgnoreCase) ? c.Definition[6..] : c.Definition));
                        break;
                }
            }

            var tableIndexes = new List<SchemaIndex>();
            foreach (var i in indexes[key])
            {
                if (i.Expression)
                {
                    warnings.Add(new("schema.index_expression", "An index on an expression was left out.", $"{schemaName}.{table}.{i.Name}"));
                    continue;
                }

                if (i.Partial)
                {
                    warnings.Add(new("schema.partial_index", "A partial index is read without its condition.", $"{schemaName}.{table}.{i.Name}"));
                }

                tableIndexes.Add(new SchemaIndex(i.Name, i.Columns, i.Unique));
            }

            tables.Add(new SchemaTable(schemaName, table, tableColumns, primary, uniques, foreignKeys, tableIndexes, checks));
        }

        return new SchemaSnapshot("postgresql", connection.ServerVersion, connection.Database, tables, warnings);
    }
}
