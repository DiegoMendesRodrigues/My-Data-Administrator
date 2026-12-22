using System.Data.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Reads the structure of one Db2 schema from <c>SYSCAT</c> (RF-MDA-040, ADR-MDA-025 and 040): the schema of the filter or,
/// without one, the current schema of the session. Ordinary tables with columns, primary, unique, foreign and check
/// constraints and the indexes that do not back a constraint. Indexes of other types are reported as warnings and left out.
/// </summary>
internal sealed class Db2SchemaReader(Db2Provider provider) : AdoNetSchemaReader(provider)
{
    private const string TablesSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @schema AND TYPE = 'T' ORDER BY TABNAME";

    private const string ColumnsSql = """
        SELECT TABNAME, COLNAME, TYPENAME, LENGTH, SCALE, NULLS, IDENTITY, DEFAULT
        FROM SYSCAT.COLUMNS WHERE TABSCHEMA = @schema ORDER BY TABNAME, COLNO
        """;

    private const string KeysSql = """
        SELECT t.TABNAME, t.CONSTNAME, t.TYPE, k.COLNAME, k.COLSEQ
        FROM SYSCAT.TABCONST t JOIN SYSCAT.KEYCOLUSE k
          ON k.CONSTNAME = t.CONSTNAME AND k.TABSCHEMA = t.TABSCHEMA AND k.TABNAME = t.TABNAME
        WHERE t.TABSCHEMA = @schema AND t.TYPE IN ('P', 'U')
        ORDER BY t.TABNAME, t.CONSTNAME, k.COLSEQ
        """;

    private const string ForeignKeysSql = """
        SELECT TABNAME, CONSTNAME, REFTABSCHEMA, REFTABNAME, DELETERULE, UPDATERULE, FK_COLNAMES, PK_COLNAMES
        FROM SYSCAT.REFERENCES WHERE TABSCHEMA = @schema ORDER BY TABNAME, CONSTNAME
        """;

    private const string ChecksSql = """
        SELECT TABNAME, CONSTNAME, TEXT FROM SYSCAT.CHECKS WHERE TABSCHEMA = @schema AND TYPE = 'C' ORDER BY TABNAME, CONSTNAME
        """;

    private const string IndexesSql = """
        SELECT i.TABNAME, i.INDNAME, i.UNIQUERULE, i.INDEXTYPE, u.COLNAME
        FROM SYSCAT.INDEXES i JOIN SYSCAT.INDEXCOLUSE u ON u.INDSCHEMA = i.INDSCHEMA AND u.INDNAME = i.INDNAME
        WHERE i.TABSCHEMA = @schema AND i.SYSTEM_REQUIRED = 0 AND i.UNIQUERULE <> 'P'
        ORDER BY i.TABNAME, i.INDNAME, u.COLSEQ
        """;

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var owner = schema;
        if (owner is null)
        {
            var current = await QueryAsync(
                connection, transaction, "SELECT CURRENT SCHEMA FROM SYSIBM.SYSDUMMY1", new Dictionary<string, object?>(),
                r => r.GetString(0).Trim(), cancellationToken).ConfigureAwait(false);
            owner = current[0];
        }

        var args = new Dictionary<string, object?> { ["schema"] = owner };
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, args, r => r.GetString(0).Trim(), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, args,
            r => (Table: r.GetString(0).Trim(), Column: r.GetString(1).Trim(),
                Type: Db2Types.Format(r.GetString(2), Int(r, 3), Int(r, 4)),
                Nullable: r.GetString(5).Trim() == "Y", Identity: r.GetString(6).Trim() == "Y", Default: SchemaTypes.CleanDefault(Text(r, 7))),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var keyRows = (await QueryAsync(connection, transaction, KeysSql, args,
            r => (Table: r.GetString(0).Trim(), Name: r.GetString(1).Trim(), Kind: r.GetString(2).Trim(), Column: r.GetString(3).Trim()),
            cancellationToken).ConfigureAwait(false)).ToLookup(k => k.Table);
        var references = (await QueryAsync(connection, transaction, ForeignKeysSql, args,
            r => (Table: r.GetString(0).Trim(), Name: r.GetString(1).Trim(), RefSchema: r.GetString(2).Trim(), RefTable: r.GetString(3).Trim(),
                OnDelete: Rule(Text(r, 4)), OnUpdate: Rule(Text(r, 5)), Columns: Names(Text(r, 6)), RefColumns: Names(Text(r, 7))),
            cancellationToken).ConfigureAwait(false)).ToLookup(f => f.Table);
        var checks = (await QueryAsync(connection, transaction, ChecksSql, args,
            r => (Table: r.GetString(0).Trim(), Name: r.GetString(1).Trim(), Expression: Text(r, 2)), cancellationToken).ConfigureAwait(false)).ToLookup(c => c.Table);
        var indexRows = (await QueryAsync(connection, transaction, IndexesSql, args,
            r => (Table: r.GetString(0).Trim(), Name: r.GetString(1).Trim(), Unique: r.GetString(2).Trim() == "U", Type: r.GetString(3).Trim(), Column: r.GetString(4).Trim()),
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
            foreach (var group in keyRows[table].GroupBy(k => (k.Name, k.Kind)))
            {
                var cols = group.Select(r => r.Column).ToArray();
                if (group.Key.Kind == "P")
                {
                    primary = new SchemaKey(group.Key.Name, cols);
                }
                else
                {
                    uniques.Add(new SchemaKey(group.Key.Name, cols));
                }
            }

            var foreignKeys = references[table]
                .Select(f => new SchemaForeignKey(f.Name, f.Columns, f.RefSchema, f.RefTable, f.RefColumns, f.OnDelete, f.OnUpdate))
                .ToArray();
            var tableChecks = checks[table].Where(c => c.Expression is not null).Select(c => new SchemaCheck(c.Name, c.Expression!)).ToArray();
            var tableIndexes = new List<SchemaIndex>();
            foreach (var index in indexRows[table].GroupBy(i => (i.Name, i.Unique, i.Type)))
            {
                if (index.Key.Type != "REG")
                {
                    warnings.Add(new("schema.index_type", $"An index of type {index.Key.Type} was left out.", $"{owner}.{table}.{index.Key.Name}"));
                    continue;
                }

                tableIndexes.Add(new SchemaIndex(index.Key.Name, index.Select(i => i.Column).ToArray(), index.Key.Unique));
            }

            tables.Add(new SchemaTable(owner, table, tableColumns, primary, uniques, foreignKeys, tableIndexes, tableChecks));
        }

        return new SchemaSnapshot("db2", connection.ServerVersion, owner, tables, warnings);
    }

    private static string Rule(string? code) => code?.Trim() switch
    {
        "C" => "CASCADE",
        "N" => "SET NULL",
        "R" => "RESTRICT",
        _ => "NO ACTION",
    };

    private static string[] Names(string? text) => (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
