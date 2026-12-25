using System.Data.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>
/// Reads the structure of one Oracle schema from the <c>ALL_*</c> views (RF-MDA-040, ADR-MDA-025 and 032): the schema of the
/// filter or, without one, the current schema of the session. Ordinary tables with their columns, primary, unique, foreign
/// and check constraints and the indexes that do not back a constraint. Function-based and bitmap indexes are reported
/// as warnings and left out; views, routines and sequences are not read.
/// </summary>
internal sealed class OracleSchemaReader(OracleProvider provider) : AdoNetSchemaReader(provider)
{
    private const string TablesSql = """
        SELECT table_name FROM all_tables
        WHERE owner = :schema AND nested = 'NO' AND (iot_type IS NULL OR iot_type = 'IOT') AND table_name NOT LIKE 'BIN$%'
          AND table_name NOT IN (SELECT mview_name FROM all_mviews WHERE owner = :schema)
          AND table_name NOT IN (SELECT table_name FROM all_external_tables WHERE owner = :schema)
        ORDER BY table_name
        """;

    private const string ColumnsSql = """
        SELECT table_name, column_name, data_type, data_length, data_precision, data_scale, char_length, char_used, nullable,
               identity_column, data_default
        FROM all_tab_columns WHERE owner = :schema ORDER BY table_name, column_id
        """;

    private const string KeysSql = """
        SELECT c.table_name, c.constraint_name, c.constraint_type, cc.position, cc.column_name,
               r.owner, r.table_name, rc.column_name, c.delete_rule
        FROM all_constraints c
        JOIN all_cons_columns cc ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name
        LEFT JOIN all_constraints r ON r.owner = c.r_owner AND r.constraint_name = c.r_constraint_name
        LEFT JOIN all_cons_columns rc ON rc.owner = r.owner AND rc.constraint_name = r.constraint_name AND rc.position = cc.position
        WHERE c.owner = :schema AND c.constraint_type IN ('P', 'U', 'R')
        ORDER BY c.table_name, c.constraint_name, cc.position
        """;

    private const string ChecksSql = """
        SELECT table_name, constraint_name, search_condition_vc FROM all_constraints
        WHERE owner = :schema AND constraint_type = 'C' AND NOT REGEXP_LIKE(search_condition_vc, '^"[^"]+" IS NOT NULL$')
        ORDER BY table_name, constraint_name
        """;

    private const string IndexesSql = """
        SELECT i.table_name, i.index_name, i.uniqueness, i.index_type, ic.column_position, ic.column_name
        FROM all_indexes i
        JOIN all_ind_columns ic ON ic.index_owner = i.owner AND ic.index_name = i.index_name
        WHERE i.table_owner = :schema AND i.index_type NOT LIKE 'LOB%'
          AND NOT EXISTS (SELECT 1 FROM all_constraints c
                          WHERE c.owner = i.owner AND c.index_name = i.index_name AND c.constraint_type IN ('P', 'U'))
        ORDER BY i.table_name, i.index_name, ic.column_position
        """;

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var owner = schema;
        if (owner is null)
        {
            var current = await QueryAsync(
                connection, transaction, "SELECT SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') FROM DUAL", new Dictionary<string, object?>(),
                r => r.GetString(0), cancellationToken).ConfigureAwait(false);
            owner = current[0];
        }

        var args = new Dictionary<string, object?> { ["schema"] = owner };
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, args, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, args,
            r => (Table: r.GetString(0), Column: r.GetString(1),
                Type: OracleTypes.Format(r.GetString(2), Number(r, 3), Number(r, 4), Number(r, 5), Number(r, 6), Text(r, 7)),
                Nullable: r.GetString(8) == "Y", Identity: Text(r, 9) == "YES", Default: SchemaTypes.CleanDefault(Text(r, 10))),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var keyRows = (await QueryAsync(connection, transaction, KeysSql, args,
            r => (Table: r.GetString(0), Name: r.GetString(1), Kind: r.GetString(2), Column: r.GetString(4),
                RefOwner: Text(r, 5), RefTable: Text(r, 6), RefColumn: Text(r, 7), OnDelete: Text(r, 8)),
            cancellationToken).ConfigureAwait(false)).ToLookup(k => k.Table);
        var checks = (await QueryAsync(connection, transaction, ChecksSql, args,
            r => (Table: r.GetString(0), Name: r.GetString(1), Expression: Text(r, 2)), cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var indexRows = (await QueryAsync(connection, transaction, IndexesSql, args,
            r => (Table: r.GetString(0), Name: r.GetString(1), Unique: r.GetString(2) == "UNIQUE", Type: r.GetString(3), Column: r.GetString(5)),
            cancellationToken).ConfigureAwait(false)).ToLookup(i => i.Table);

        var tables = new List<SchemaTable>();
        foreach (var table in names)
        {
            var tableColumns = columns[table].Select(c =>
            {
                var portable = SchemaTypes.Map(c.Type);
                return new SchemaColumn(c.Column, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, c.Nullable, c.Identity ? null : c.Default, c.Identity);
            }).ToArray();

            SchemaKey? primary = null;
            var uniques = new List<SchemaKey>();
            var foreignKeys = new List<SchemaForeignKey>();
            foreach (var group in keyRows[table].GroupBy(k => (k.Name, k.Kind)))
            {
                var rows = group.ToArray();
                var cols = rows.Select(r => r.Column).ToArray();
                switch (group.Key.Kind)
                {
                    case "P":
                        primary = new SchemaKey(group.Key.Name, cols);
                        break;
                    case "U":
                        uniques.Add(new SchemaKey(group.Key.Name, cols));
                        break;
                    default:
                        var first = rows[0];
                        foreignKeys.Add(new SchemaForeignKey(
                            group.Key.Name, cols, first.RefOwner, first.RefTable ?? string.Empty, rows.Select(r => r.RefColumn ?? string.Empty).ToArray(),
                            first.OnDelete ?? "NO ACTION", "NO ACTION"));
                        break;
                }
            }

            var tableChecks = checks[table].Where(c => c.Expression is not null).Select(c => new SchemaCheck(c.Name, c.Expression!)).ToArray();
            var tableIndexes = new List<SchemaIndex>();
            foreach (var index in indexRows[table].GroupBy(i => (i.Name, i.Unique, i.Type)))
            {
                if (!index.Key.Type.StartsWith("NORMAL", StringComparison.Ordinal) || index.Key.Type.StartsWith("FUNCTION", StringComparison.Ordinal))
                {
                    warnings.Add(new("schema.index_type", $"An index of type {index.Key.Type} was left out.", $"{owner}.{table}.{index.Key.Name}"));
                    continue;
                }

                tableIndexes.Add(new SchemaIndex(index.Key.Name, index.Select(i => i.Column).ToArray(), index.Key.Unique));
            }

            tables.Add(new SchemaTable(owner, table, tableColumns, primary, uniques, foreignKeys, tableIndexes, tableChecks));
        }

        return new SchemaSnapshot("oracle", connection.ServerVersion, owner, tables, warnings);
    }

    private static int? Number(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
}
