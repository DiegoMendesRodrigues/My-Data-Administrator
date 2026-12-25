using System.Data.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>
/// Reads the structure of a SQL Server database from the <c>sys</c> catalog views (RF-MDA-040, ADR-MDA-025): user tables with
/// columns, primary and unique keys, foreign keys, check constraints and the nonclustered indexes. Without a schema filter
/// it reads every schema but <c>sys</c> and <c>INFORMATION_SCHEMA</c>. Views, routines and sequences are not read.
/// </summary>
internal sealed class SqlServerSchemaReader(SqlServerProvider provider) : AdoNetSchemaReader(provider)
{
    private const string TableFilter = "t.is_ms_shipped = 0 AND s.name NOT IN ('sys', 'INFORMATION_SCHEMA') AND (@schema IS NULL OR s.name = @schema)";

    private const string TablesSql = $"""
        SELECT s.name, t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE t.is_external = 0 AND {TableFilter} ORDER BY s.name, t.name
        """;

    private const string ColumnsSql = $"""
        SELECT s.name, t.name, c.name,
               CASE WHEN ty.name = 'timestamp' THEN 'rowversion'
                    WHEN ty.name IN ('varchar', 'char', 'varbinary', 'binary') THEN ty.name + '(' + CASE WHEN c.max_length = -1 THEN 'max' ELSE CAST(c.max_length AS varchar(10)) END + ')'
                    WHEN ty.name IN ('nvarchar', 'nchar') THEN ty.name + '(' + CASE WHEN c.max_length = -1 THEN 'max' ELSE CAST(c.max_length / 2 AS varchar(10)) END + ')'
                    WHEN ty.name IN ('decimal', 'numeric') THEN ty.name + '(' + CAST(c.precision AS varchar(10)) + ',' + CAST(c.scale AS varchar(10)) + ')'
                    WHEN ty.name IN ('datetime2', 'datetimeoffset', 'time') THEN ty.name + '(' + CAST(c.scale AS varchar(10)) + ')'
                    ELSE ty.name END,
               c.is_nullable, dc.definition, c.is_identity, c.is_computed
        FROM sys.columns c
        JOIN sys.tables t ON t.object_id = c.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id
        LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
        WHERE {TableFilter} ORDER BY s.name, t.name, c.column_id
        """;

    private const string ColumnExtrasSql = $"""
        SELECT s.name, t.name, c.name
        FROM sys.columns c
        JOIN sys.tables t ON t.object_id = c.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE c.collation_name IS NOT NULL AND c.collation_name <> CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS sysname) AND {TableFilter}
        """;

    private const string KeysAndIndexesSql = $"""
        SELECT s.name, t.name, i.name, i.is_primary_key, i.is_unique_constraint, i.is_unique, i.has_filter, ic.key_ordinal, c.name
        FROM sys.indexes i
        JOIN sys.tables t ON t.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0 AND ic.key_ordinal > 0
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.type IN (1, 2) AND i.is_hypothetical = 0 AND {TableFilter}
        ORDER BY s.name, t.name, i.name, ic.key_ordinal
        """;

    private const string ForeignKeysSql = $"""
        SELECT s.name, t.name, fk.name, fkc.constraint_column_id, pc.name,
               rs.name, rt.name, rc.name, fk.delete_referential_action_desc, fk.update_referential_action_desc
        FROM sys.foreign_keys fk
        JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
        JOIN sys.tables t ON t.object_id = fk.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
        JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id
        JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
        JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
        WHERE {TableFilter}
        ORDER BY s.name, t.name, fk.name, fkc.constraint_column_id
        """;

    private const string ChecksSql = $"""
        SELECT s.name, t.name, cc.name, cc.definition
        FROM sys.check_constraints cc
        JOIN sys.tables t ON t.object_id = cc.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE {TableFilter} ORDER BY s.name, t.name, cc.name
        """;

    /// <inheritdoc />
    protected override async Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken)
    {
        var args = new Dictionary<string, object?> { ["schema"] = schema };
        var warnings = new List<SchemaWarning>();
        var names = await QueryAsync(connection, transaction, TablesSql, args, r => (Schema: r.GetString(0), Name: r.GetString(1)), cancellationToken).ConfigureAwait(false);
        var columns = (await QueryAsync(connection, transaction, ColumnsSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Column: r.GetString(2), Type: r.GetString(3), Nullable: Flag(r, 4), Default: Text(r, 5), Identity: Flag(r, 6), Computed: Flag(r, 7)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));
        var keyRows = (await QueryAsync(connection, transaction, KeysAndIndexesSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Primary: Flag(r, 3), UniqueConstraint: Flag(r, 4), Unique: Flag(r, 5), Filtered: Flag(r, 6), Column: r.GetString(8)),
            cancellationToken).ConfigureAwait(false)).ToLookup(k => (k.Schema, k.Table));
        var foreignRows = (await QueryAsync(connection, transaction, ForeignKeysSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Column: r.GetString(4), RefSchema: r.GetString(5), RefTable: r.GetString(6), RefColumn: r.GetString(7),
                OnDelete: r.GetString(8).Replace('_', ' '), OnUpdate: r.GetString(9).Replace('_', ' ')),
            cancellationToken).ConfigureAwait(false)).ToLookup(f => (f.Schema, f.Table));
        var checks = (await QueryAsync(connection, transaction, ChecksSql, args,
            r => (Schema: r.GetString(0), Table: r.GetString(1), Name: r.GetString(2), Expression: r.GetString(3)),
            cancellationToken).ConfigureAwait(false)).ToLookup(c => (c.Schema, c.Table));

        var extras = await QueryAsync(connection, transaction, ColumnExtrasSql, args, r => $"{r.GetString(0)}.{r.GetString(1)}.{r.GetString(2)}", cancellationToken).ConfigureAwait(false);
        warnings.AddRange(extras.Select(e => new SchemaWarning("schema.column_extra", "The column has attributes (comment, collation or generation) that altering it would lose.", e)));

        var tables = new List<SchemaTable>();
        foreach (var (schemaName, table) in names)
        {
            var key = (schemaName, table);
            var tableColumns = new List<SchemaColumn>();
            foreach (var c in columns[key])
            {
                if (c.Computed)
                {
                    warnings.Add(new("schema.computed_column", "A computed column is read as an ordinary column, without its expression.", $"{schemaName}.{table}.{c.Column}"));
                }

                var portable = SchemaTypes.Map(c.Type);
                tableColumns.Add(new SchemaColumn(c.Column, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, c.Nullable, UnwrapDefault(c.Default), c.Identity));
            }

            SchemaKey? primary = null;
            var uniques = new List<SchemaKey>();
            var indexes = new List<SchemaIndex>();
            foreach (var group in keyRows[key].GroupBy(k => k.Name))
            {
                var first = group.First();
                var cols = group.Select(g => g.Column).ToArray();
                if (first.Primary)
                {
                    primary = new SchemaKey(group.Key, cols);
                }
                else if (first.UniqueConstraint)
                {
                    uniques.Add(new SchemaKey(group.Key, cols));
                }
                else
                {
                    if (first.Filtered)
                    {
                        warnings.Add(new("schema.partial_index", "A filtered index is read without its condition.", $"{schemaName}.{table}.{group.Key}"));
                    }

                    indexes.Add(new SchemaIndex(group.Key, cols, first.Unique));
                }
            }

            var foreignKeys = foreignRows[key].GroupBy(f => f.Name).Select(g =>
            {
                var first = g.First();
                return new SchemaForeignKey(g.Key, g.Select(x => x.Column).ToArray(), first.RefSchema, first.RefTable, g.Select(x => x.RefColumn).ToArray(), first.OnDelete, first.OnUpdate);
            }).ToArray();

            tables.Add(new SchemaTable(schemaName, table, tableColumns, primary, uniques, foreignKeys, indexes,
                [.. checks[key].Select(c => new SchemaCheck(c.Name, c.Expression))]));
        }

        return new SchemaSnapshot(SqlServerConnector.Id, connection.ServerVersion, connection.Database, tables, warnings);
    }

    /// <summary>SQL Server stores a default as <c>((0))</c> or <c>('x')</c>: drops the redundant outer parentheses.</summary>
    internal static string? UnwrapDefault(string? definition)
    {
        var text = definition?.Trim();
        while (text is { Length: > 1 } && text[0] == '(' && text[^1] == ')' && Balanced(text[1..^1]))
        {
            text = text[1..^1].Trim();
        }

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static bool Balanced(string text)
    {
        var depth = 0;
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
            }
            else if (!quoted && ch == '(')
            {
                depth++;
            }
            else if (!quoted && ch == ')' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0 && !quoted;
    }
}
