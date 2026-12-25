using System.Data.Common;
using System.Globalization;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>
/// Reads the structure of a Firebird database from the <c>RDB$</c> tables (RF-MDA-040, ADR-MDA-025 and 033): tables with their
/// columns, primary, unique, foreign and check constraints and the indexes that do not back a constraint. There are no
/// schemas, so the tables carry no schema name. Expression indexes are warnings; views, routines and sequences are not read.
/// </summary>
internal sealed class FirebirdSchemaReader(FirebirdProvider provider) : AdoNetSchemaReader(provider)
{
    private const string TablesSql = "SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$VIEW_BLR IS NULL AND RDB$EXTERNAL_FILE IS NULL ORDER BY 1";

    private const string ColumnsSql = """
        SELECT TRIM(rf.RDB$RELATION_NAME), TRIM(rf.RDB$FIELD_NAME), f.RDB$FIELD_TYPE, f.RDB$FIELD_SUB_TYPE, f.RDB$FIELD_PRECISION, f.RDB$FIELD_SCALE,
               f.RDB$FIELD_LENGTH, f.RDB$CHARACTER_LENGTH,
               CASE WHEN COALESCE(rf.RDB$NULL_FLAG, f.RDB$NULL_FLAG, 0) = 1 THEN 0 ELSE 1 END,
               COALESCE(rf.RDB$DEFAULT_SOURCE, f.RDB$DEFAULT_SOURCE), rf.RDB$IDENTITY_TYPE
        FROM RDB$RELATION_FIELDS rf
        JOIN RDB$FIELDS f ON f.RDB$FIELD_NAME = rf.RDB$FIELD_SOURCE
        JOIN RDB$RELATIONS r ON r.RDB$RELATION_NAME = rf.RDB$RELATION_NAME
        WHERE COALESCE(r.RDB$SYSTEM_FLAG, 0) = 0 AND r.RDB$VIEW_BLR IS NULL
        ORDER BY rf.RDB$RELATION_NAME, rf.RDB$FIELD_POSITION
        """;

    private const string KeysSql = """
        SELECT TRIM(rc.RDB$RELATION_NAME), TRIM(rc.RDB$CONSTRAINT_NAME), TRIM(rc.RDB$CONSTRAINT_TYPE), s.RDB$FIELD_POSITION, TRIM(s.RDB$FIELD_NAME),
               TRIM(uq.RDB$RELATION_NAME), TRIM(rs.RDB$FIELD_NAME), TRIM(ref.RDB$DELETE_RULE), TRIM(ref.RDB$UPDATE_RULE)
        FROM RDB$RELATION_CONSTRAINTS rc
        JOIN RDB$INDEX_SEGMENTS s ON s.RDB$INDEX_NAME = rc.RDB$INDEX_NAME
        LEFT JOIN RDB$REF_CONSTRAINTS ref ON ref.RDB$CONSTRAINT_NAME = rc.RDB$CONSTRAINT_NAME
        LEFT JOIN RDB$RELATION_CONSTRAINTS uq ON uq.RDB$CONSTRAINT_NAME = ref.RDB$CONST_NAME_UQ
        LEFT JOIN RDB$INDEX_SEGMENTS rs ON rs.RDB$INDEX_NAME = uq.RDB$INDEX_NAME AND rs.RDB$FIELD_POSITION = s.RDB$FIELD_POSITION
        WHERE rc.RDB$CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY')
        ORDER BY rc.RDB$RELATION_NAME, rc.RDB$CONSTRAINT_NAME, s.RDB$FIELD_POSITION
        """;

    private const string ChecksSql = """
        SELECT TRIM(rc.RDB$RELATION_NAME), TRIM(rc.RDB$CONSTRAINT_NAME), t.RDB$TRIGGER_SOURCE
        FROM RDB$RELATION_CONSTRAINTS rc
        JOIN RDB$CHECK_CONSTRAINTS cc ON cc.RDB$CONSTRAINT_NAME = rc.RDB$CONSTRAINT_NAME
        JOIN RDB$TRIGGERS t ON t.RDB$TRIGGER_NAME = cc.RDB$TRIGGER_NAME
        WHERE rc.RDB$CONSTRAINT_TYPE = 'CHECK'
        ORDER BY rc.RDB$RELATION_NAME, rc.RDB$CONSTRAINT_NAME
        """;

    private const string IndexesSql = """
        SELECT TRIM(i.RDB$RELATION_NAME), TRIM(i.RDB$INDEX_NAME), COALESCE(i.RDB$UNIQUE_FLAG, 0), s.RDB$FIELD_POSITION, TRIM(s.RDB$FIELD_NAME),
               CASE WHEN i.RDB$EXPRESSION_BLR IS NULL THEN 0 ELSE 1 END
        FROM RDB$INDICES i
        LEFT JOIN RDB$INDEX_SEGMENTS s ON s.RDB$INDEX_NAME = i.RDB$INDEX_NAME
        WHERE COALESCE(i.RDB$SYSTEM_FLAG, 0) = 0
          AND NOT EXISTS (SELECT 1 FROM RDB$RELATION_CONSTRAINTS c WHERE c.RDB$INDEX_NAME = i.RDB$INDEX_NAME)
        ORDER BY i.RDB$RELATION_NAME, i.RDB$INDEX_NAME, s.RDB$FIELD_POSITION
        """;

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var none = new Dictionary<string, object?>();
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, none, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, none,
            r => (Table: r.GetString(0), Column: r.GetString(1),
                Type: FirebirdTypes.Format(Int(r, 2), Number(r, 3), Number(r, 4), Number(r, 5), Number(r, 6), Number(r, 7)),
                Nullable: Int(r, 8) == 1, Default: FirebirdTypes.CleanDefault(Text(r, 9)), Identity: !r.IsDBNull(10)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var keyRows = (await QueryAsync(connection, transaction, KeysSql, none,
            r => (Table: r.GetString(0), Name: r.GetString(1), Kind: r.GetString(2), Column: r.GetString(4),
                RefTable: Text(r, 5), RefColumn: Text(r, 6), OnDelete: Text(r, 7), OnUpdate: Text(r, 8)),
            cancellationToken).ConfigureAwait(false)).ToLookup(k => k.Table);
        var checks = (await QueryAsync(connection, transaction, ChecksSql, none,
            r => (Table: r.GetString(0), Name: r.GetString(1), Source: Provider(r, 2)), cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var indexRows = (await QueryAsync(connection, transaction, IndexesSql, none,
            r => (Table: r.GetString(0), Name: r.GetString(1), Unique: Int(r, 2) == 1, Column: Text(r, 4), Expression: Int(r, 5) == 1),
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
                    case "PRIMARY KEY":
                        primary = new SchemaKey(group.Key.Name, cols);
                        break;
                    case "UNIQUE":
                        uniques.Add(new SchemaKey(group.Key.Name, cols));
                        break;
                    default:
                        var first = rows[0];
                        foreignKeys.Add(new SchemaForeignKey(
                            group.Key.Name, cols, null, first.RefTable ?? string.Empty, rows.Select(r => r.RefColumn ?? string.Empty).ToArray(),
                            first.OnDelete ?? "NO ACTION", first.OnUpdate ?? "NO ACTION"));
                        break;
                }
            }

            var tableChecks = checks[table].Where(c => c.Source is not null).Select(c => new SchemaCheck(c.Name, CheckExpression(c.Source!))).ToArray();
            var tableIndexes = new List<SchemaIndex>();
            foreach (var index in indexRows[table].GroupBy(i => (i.Name, i.Unique, i.Expression)))
            {
                if (index.Key.Expression)
                {
                    warnings.Add(new("schema.index_expression", "An index on an expression was left out.", $"{table}.{index.Key.Name}"));
                    continue;
                }

                tableIndexes.Add(new SchemaIndex(index.Key.Name, index.Where(i => i.Column is not null).Select(i => i.Column!).ToArray(), index.Key.Unique));
            }

            tables.Add(new SchemaTable(null, table, tableColumns, primary, uniques, foreignKeys, tableIndexes, tableChecks));
        }

        return new SchemaSnapshot("firebird", connection.ServerVersion, null, tables, warnings);
    }

    private static string CheckExpression(string source)
    {
        var text = source.Trim();
        return text.StartsWith("CHECK", StringComparison.OrdinalIgnoreCase) ? text[5..].Trim() : text;
    }

    private string? Provider(DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : provider.ReadValue(reader, ordinal)?.ToString();

    private static int? Number(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
