using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Reads the structure of a SQLite database from its catalog and pragmas (RF-MDA-040, ADR-MDA-025). Check
/// constraints are not read (SQLite exposes them only as SQL text) and said so in the warnings.
/// </summary>
internal sealed class SqliteSchemaReader : ISchemaReader
{
    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken)
    {
        if (session is not SqliteSession sqlite)
        {
            return Task.FromResult<Result<SchemaSnapshot>>(SqliteErrors.SessionMismatch);
        }

        return sqlite.RunAsync<SchemaSnapshot>((connection, transaction) => Read(connection, transaction, schema), cancellationToken);
    }

    private static Result<SchemaSnapshot> Read(SqliteConnection connection, SqliteTransaction? transaction, string? only)
    {
        var warnings = new List<SchemaWarning>();
        var schemas = new List<(string Name, string? File)>();
        using (var command = Command(connection, transaction, "SELECT name, file FROM pragma_database_list ORDER BY seq"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var name = reader.GetString(0);
                if (!name.Equals("temp", StringComparison.OrdinalIgnoreCase) && (only is null || name.Equals(only, StringComparison.OrdinalIgnoreCase)))
                {
                    schemas.Add((name, reader.IsDBNull(1) ? null : reader.GetString(1)));
                }
            }
        }

        var tables = new List<SchemaTable>();
        foreach (var (schemaName, _) in schemas)
        {
            foreach (var (name, sql) in TableNames(connection, transaction, schemaName))
            {
                if (sql is not null && sql.StartsWith("CREATE VIRTUAL", StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add(new("schema.virtual_table", "A virtual table was left out.", $"{schemaName}.{name}"));
                    continue;
                }

                if (sql is not null && sql.Contains("CHECK", StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add(new("schema.checks_not_read", "Check constraints of SQLite are not read.", $"{schemaName}.{name}"));
                }

                tables.Add(ReadTable(connection, transaction, schemaName, name, sql, warnings));
            }
        }

        tables = [.. tables.Select(t => ResolveImplicitReferences(t, tables))];
        var main = schemas.FirstOrDefault(s => s.Name.Equals("main", StringComparison.OrdinalIgnoreCase)).File;
        var databaseName = string.IsNullOrEmpty(main) ? null : Path.GetFileName(main);
        return new SchemaSnapshot("sqlite", ScalarString(connection, transaction, "SELECT sqlite_version()"), databaseName, tables, warnings);
    }

    private static List<(string Name, string? Sql)> TableNames(SqliteConnection connection, SqliteTransaction? transaction, string schema)
    {
        using var command = Command(
            connection,
            transaction,
            $"SELECT name, sql FROM {SqliteObjectId.Quote(schema)}.sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name");
        using var reader = command.ExecuteReader();
        var result = new List<(string, string?)>();
        while (reader.Read())
        {
            result.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
        }

        return result;
    }

    private static SchemaTable ReadTable(
        SqliteConnection connection, SqliteTransaction? transaction, string schema, string table, string? sql, List<SchemaWarning> warnings)
    {
        var raw = new List<(string Name, string Type, bool NotNull, string? Default, int Pk)>();
        using (var command = Command(connection, transaction, "SELECT name, type, \"notnull\", dflt_value, pk, hidden FROM pragma_table_xinfo($t, $s) ORDER BY cid"))
        {
            command.Parameters.AddWithValue("$t", table);
            command.Parameters.AddWithValue("$s", schema);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (reader.GetInt64(5) == 1)
                {
                    continue;
                }

                raw.Add((reader.GetString(0), reader.IsDBNull(1) ? string.Empty : reader.GetString(1), reader.GetInt64(2) != 0,
                    reader.IsDBNull(3) ? null : reader.GetString(3), (int)reader.GetInt64(4)));
            }
        }

        var keyColumns = raw.Where(c => c.Pk > 0).OrderBy(c => c.Pk).Select(c => c.Name).ToArray();
        var withoutRowId = sql is not null && sql.Contains("WITHOUT ROWID", StringComparison.OrdinalIgnoreCase);
        var columns = raw.Select(c =>
        {
            var portable = SchemaTypes.Map(c.Type);
            var rowIdAlias = keyColumns.Length == 1 && c.Pk > 0 && !withoutRowId && c.Type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase);
            return new SchemaColumn(c.Name, c.Type, portable.Type, portable.Length, portable.Precision, portable.Scale, !c.NotNull && c.Pk == 0, c.Default, rowIdAlias);
        }).ToArray();

        var foreignKeys = new List<SchemaForeignKey>();
        using (var command = Command(connection, transaction, "SELECT id, seq, \"table\", \"from\", \"to\", on_update, on_delete FROM pragma_foreign_key_list($t, $s) ORDER BY id, seq"))
        {
            command.Parameters.AddWithValue("$t", table);
            command.Parameters.AddWithValue("$s", schema);
            using var reader = command.ExecuteReader();
            var groups = new SortedDictionary<long, (string Table, List<string> From, List<string?> To, string Update, string Delete)>();
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                if (!groups.TryGetValue(id, out var g))
                {
                    g = (reader.GetString(2), [], [], reader.GetString(5), reader.GetString(6));
                    groups[id] = g;
                }

                g.From.Add(reader.GetString(3));
                g.To.Add(reader.IsDBNull(4) ? null : reader.GetString(4));
            }

            foreach (var g in groups.Values)
            {
                // An empty target means "the primary key of the referenced table": resolved once every table is read.
                foreignKeys.Add(new SchemaForeignKey(null, g.From, schema, g.Table, [.. g.To.Select(t => t ?? string.Empty)], g.Delete, g.Update));
            }
        }

        var indexes = new List<SchemaIndex>();
        var uniques = new List<SchemaKey>();
        var indexList = new List<(string Name, bool Unique, string Origin, bool Partial)>();
        using (var command = Command(connection, transaction, "SELECT name, \"unique\", origin, partial FROM pragma_index_list($t, $s) ORDER BY seq"))
        {
            command.Parameters.AddWithValue("$t", table);
            command.Parameters.AddWithValue("$s", schema);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                indexList.Add((reader.GetString(0), reader.GetInt64(1) != 0, reader.GetString(2), reader.GetInt64(3) != 0));
            }
        }

        foreach (var index in indexList.Where(i => i.Origin != "pk"))
        {
            var names = new List<string>();
            var expression = false;
            using (var command = Command(connection, transaction, "SELECT name FROM pragma_index_info($i, $s) ORDER BY seqno"))
            {
                command.Parameters.AddWithValue("$i", index.Name);
                command.Parameters.AddWithValue("$s", schema);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(0))
                    {
                        expression = true;
                    }
                    else
                    {
                        names.Add(reader.GetString(0));
                    }
                }
            }

            if (expression)
            {
                warnings.Add(new("schema.index_expression", "An index on an expression was left out.", $"{schema}.{table}.{index.Name}"));
                continue;
            }

            if (index.Partial)
            {
                warnings.Add(new("schema.partial_index", "A partial index is read without its condition.", $"{schema}.{table}.{index.Name}"));
            }

            if (index.Origin == "u")
            {
                uniques.Add(new SchemaKey(null, names));
            }
            else
            {
                indexes.Add(new SchemaIndex(index.Name, names, index.Unique));
            }
        }

        return new SchemaTable(schema, table, columns, keyColumns.Length == 0 ? null : new SchemaKey(null, keyColumns), [.. uniques.OrderBy(u => string.Join(',', u.Columns), StringComparer.Ordinal)], foreignKeys,
            [.. indexes.OrderBy(i => i.Name, StringComparer.Ordinal)], []);
    }

    private static SchemaTable ResolveImplicitReferences(SchemaTable table, List<SchemaTable> all)
    {
        if (!table.ForeignKeys.Any(f => f.ReferencedColumns.Any(string.IsNullOrEmpty)))
        {
            return table;
        }

        var resolved = table.ForeignKeys.Select(f =>
        {
            if (!f.ReferencedColumns.Any(string.IsNullOrEmpty))
            {
                return f;
            }

            var target = all.FirstOrDefault(t => t.Schema == f.ReferencedSchema && t.Name.Equals(f.ReferencedTable, StringComparison.OrdinalIgnoreCase));
            var key = target?.PrimaryKey?.Columns;
            return key is not null && key.Count == f.Columns.Count ? f with { ReferencedColumns = key } : f;
        }).ToArray();
        return table with { ForeignKeys = resolved };
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction, string text)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = text;
        return command;
    }

    private static string? ScalarString(SqliteConnection connection, SqliteTransaction? transaction, string text)
    {
        using var command = Command(connection, transaction, text);
        return command.ExecuteScalar() as string;
    }
}
