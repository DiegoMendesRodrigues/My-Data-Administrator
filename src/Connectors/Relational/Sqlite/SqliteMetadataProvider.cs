using System.Globalization;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Metadata tree: attached databases (schemas) → tables and views → columns, indexes and
/// triggers. <see cref="MetadataQuery.ContinuationToken"/> is the number of items already read.
/// </summary>
internal sealed class SqliteMetadataProvider : IMetadataProvider
{
    private static readonly Dictionary<string, string?> NoProperties = [];

    public static Error InvalidObjectId { get; } =
        Error.Validation("sqlite.invalid_object_id", "The object identifier is not valid for SQLite.");

    public static Error InvalidContinuation { get; } =
        Error.Validation("sqlite.invalid_continuation", "The continuation token is not valid.");

    public Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session,
        MetadataQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (session is not SqliteSession sqlite)
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(SqliteErrors.SessionMismatch);
        }

        SqliteObjectId? parent = null;
        if (query.ParentId is not null && !SqliteObjectId.TryParse(query.ParentId, out parent))
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(InvalidObjectId);
        }

        var offset = 0;
        if (query.ContinuationToken is not null
            && (!int.TryParse(query.ContinuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(InvalidContinuation);
        }

        return sqlite.RunAsync<IReadOnlyList<DatabaseObject>>(
            (connection, transaction) =>
            {
                var children = parent?.Kind switch
                {
                    null => Schemas(connection, transaction),
                    // Indexes asked of a database are the ones of all its tables.
                    DatabaseObjectKind.Schema when query.Kind == DatabaseObjectKind.Index => SchemaIndexes(connection, transaction, parent.Schema),
                    DatabaseObjectKind.Schema when query.Kind == DatabaseObjectKind.Trigger => SchemaTriggers(connection, transaction, parent.Schema),
                    DatabaseObjectKind.Schema => TablesAndViews(connection, transaction, parent.Schema),
                    DatabaseObjectKind.Table => [
                        .. Columns(connection, transaction, parent),
                        .. Indexes(connection, transaction, parent),
                        .. Triggers(connection, transaction, parent),
                        .. ForeignKeys(connection, transaction, parent),
                    ],
                    DatabaseObjectKind.View => Columns(connection, transaction, parent),
                    _ => [],
                };

                return children
                    .Where(o => query.Kind is null || o.Kind == query.Kind)
                    .Where(o => string.IsNullOrEmpty(query.SearchText)
                        || o.Name.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase))
                    .Skip(offset)
                    .Take(query.PageSize)
                    .ToArray();
            },
            cancellationToken);
    }

    public Task<Result<string>> GetCreateScriptAsync(
        IDatabaseSession session,
        string objectId,
        CancellationToken cancellationToken)
    {
        if (session is not SqliteSession sqlite)
        {
            return Task.FromResult<Result<string>>(SqliteErrors.SessionMismatch);
        }

        if (!SqliteObjectId.TryParse(objectId, out var id))
        {
            return Task.FromResult<Result<string>>(InvalidObjectId);
        }

        if (id.Kind is DatabaseObjectKind.Schema or DatabaseObjectKind.Column)
        {
            return Task.FromResult<Result<string>>(SqliteErrors.UnsupportedObject(id.Kind.ToString()));
        }

        return sqlite.RunAsync<string>(
            (connection, transaction) =>
            {
                using var command = Command(
                    connection,
                    transaction,
                    $"SELECT sql FROM {SqliteObjectId.Quote(id.Schema)}.sqlite_schema WHERE type = $type AND name = $name");
                command.Parameters.AddWithValue("$type", SqliteObjectId.KindName(id.Kind));
                command.Parameters.AddWithValue("$name", id.Name);
                using var reader = command.ExecuteReader();
                if (!reader.Read())
                {
                    return SqliteErrors.ObjectNotFound;
                }

                // Automatic indexes (from UNIQUE and PRIMARY KEY) have no SQL of their own.
                return reader.IsDBNull(0)
                    ? SqliteErrors.UnsupportedObject("automatic index")
                    : reader.GetString(0) + ";";
            },
            cancellationToken);
    }

    private static List<DatabaseObject> Schemas(SqliteConnection connection, SqliteTransaction? transaction)
    {
        using var command = Command(connection, transaction, "SELECT name, file FROM pragma_database_list ORDER BY seq");
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            var name = reader.GetString(0);
            var id = SqliteObjectId.ForSchema(name);
            var properties = new Dictionary<string, string?> { ["file"] = reader.IsDBNull(1) ? null : reader.GetString(1) };
            result.Add(new DatabaseObject(id.Value, name, DatabaseObjectKind.Schema, null, name, null, null, null, null, properties));
        }

        return result;
    }

    private static List<DatabaseObject> TablesAndViews(SqliteConnection connection, SqliteTransaction? transaction, string schema)
    {
        using var command = Command(
            connection,
            transaction,
            $"SELECT name, type FROM {SqliteObjectId.Quote(schema)}.sqlite_schema " +
            "WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name");
        using var reader = command.ExecuteReader();
        var parentId = SqliteObjectId.ForSchema(schema).Value;
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            var name = reader.GetString(0);
            var kind = reader.GetString(1) == "view" ? DatabaseObjectKind.View : DatabaseObjectKind.Table;
            var id = new SqliteObjectId(kind, schema, null, name);
            result.Add(new DatabaseObject(id.Value, name, kind, parentId, schema, null, null, null, null, NoProperties));
        }

        return result;
    }

    private static List<DatabaseObject> Columns(SqliteConnection connection, SqliteTransaction? transaction, SqliteObjectId table)
    {
        using var command = Command(
            connection,
            transaction,
            "SELECT name, type, \"notnull\", pk, hidden FROM pragma_table_xinfo($table, $schema) ORDER BY cid");
        command.Parameters.AddWithValue("$table", table.Name);
        command.Parameters.AddWithValue("$schema", table.Schema);
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            // hidden = 1: hidden column of a virtual table.
            if (reader.GetInt64(4) == 1)
            {
                continue;
            }

            var name = reader.GetString(0);
            var type = reader.IsDBNull(1) ? null : reader.GetString(1);
            var id = new SqliteObjectId(DatabaseObjectKind.Column, table.Schema, table.Name, name);
            var properties = new Dictionary<string, string?>
            {
                ["generated"] = reader.GetInt64(4) is 2 or 3 ? "true" : "false",
            };
            result.Add(new DatabaseObject(
                id.Value,
                name,
                DatabaseObjectKind.Column,
                table.Value,
                table.Schema,
                string.IsNullOrEmpty(type) ? null : type,
                reader.GetInt64(2) == 0,
                reader.GetInt64(3) > 0,
                type,
                properties));
        }

        reader.Close();
        if (result.Count > 0 && !result.Any(c => c.IsPrimaryKey == true))
        {
            MarkRowKey(connection, transaction, table, result);
        }

        return result;
    }

    /// <summary>Marks the columns of the smallest unique index without predicate whose columns are all NOT NULL (ADR-MDA-021).</summary>
    private static void MarkRowKey(SqliteConnection connection, SqliteTransaction? transaction, SqliteObjectId table, List<DatabaseObject> columns)
    {
        var notNull = columns.Where(c => c.IsNullable == false).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var candidates = new List<string>();
        using (var list = Command(
            connection, transaction, "SELECT name FROM pragma_index_list($table, $schema) WHERE \"unique\" = 1 AND partial = 0 AND origin <> 'pk'"))
        {
            list.Parameters.AddWithValue("$table", table.Name);
            list.Parameters.AddWithValue("$schema", table.Schema);
            using var reader = list.ExecuteReader();
            while (reader.Read())
            {
                candidates.Add(reader.GetString(0));
            }
        }

        List<string>? best = null;
        foreach (var index in candidates.Order(StringComparer.Ordinal))
        {
            var names = new List<string>();
            using var info = Command(connection, transaction, "SELECT name FROM pragma_index_info($index, $schema) ORDER BY seqno");
            info.Parameters.AddWithValue("$index", index);
            info.Parameters.AddWithValue("$schema", table.Schema);
            using var reader = info.ExecuteReader();
            while (reader.Read())
            {
                names.Add(reader.IsDBNull(0) ? string.Empty : reader.GetString(0));
            }

            if (names.Count > 0 && names.All(n => n.Length > 0 && notNull.Contains(n)) && (best is null || names.Count < best.Count))
            {
                best = names;
            }
        }

        if (best is null)
        {
            return;
        }

        for (var i = 0; i < columns.Count; i++)
        {
            if (best.Contains(columns[i].Name))
            {
                columns[i] = columns[i] with { Properties = new Dictionary<string, string?>(columns[i].Properties) { [DatabaseObject.RowKeyProperty] = "true" } };
            }
        }
    }

    private static List<DatabaseObject> Indexes(SqliteConnection connection, SqliteTransaction? transaction, SqliteObjectId table)
    {
        using var command = Command(
            connection,
            transaction,
            "SELECT name, \"unique\", origin FROM pragma_index_list($table, $schema) ORDER BY name");
        command.Parameters.AddWithValue("$table", table.Name);
        command.Parameters.AddWithValue("$schema", table.Schema);
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            result.Add(Index(table, reader.GetString(0), reader.GetInt64(1) == 1, reader.GetString(2)));
        }

        return result;
    }

    private static List<DatabaseObject> SchemaIndexes(SqliteConnection connection, SqliteTransaction? transaction, string schema)
    {
        using var command = Command(
            connection,
            transaction,
            $"SELECT i.name, t.name, i.\"unique\", i.origin FROM {SqliteObjectId.Quote(schema)}.sqlite_schema AS t, pragma_index_list(t.name, $schema) AS i " +
            "WHERE t.type = 'table' AND t.name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY i.name, t.name");
        command.Parameters.AddWithValue("$schema", schema);
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            var table = new SqliteObjectId(DatabaseObjectKind.Table, schema, null, reader.GetString(1));
            result.Add(Index(table, reader.GetString(0), reader.GetInt64(2) == 1, reader.GetString(3)));
        }

        return result;
    }

    private static DatabaseObject Index(SqliteObjectId table, string name, bool unique, string origin)
    {
        var id = new SqliteObjectId(DatabaseObjectKind.Index, table.Schema, null, name);
        var properties = new Dictionary<string, string?>
        {
            ["unique"] = unique ? "true" : "false",
            ["origin"] = origin,
            [DatabaseObject.TableProperty] = table.Name,
        };
        return new DatabaseObject(id.Value, name, DatabaseObjectKind.Index, table.Value, table.Schema, null, null, null, null, properties);
    }

    private static List<DatabaseObject> Triggers(SqliteConnection connection, SqliteTransaction? transaction, SqliteObjectId table)
    {
        using var command = Command(
            connection,
            transaction,
            $"SELECT name FROM {SqliteObjectId.Quote(table.Schema)}.sqlite_schema WHERE type = 'trigger' AND tbl_name = $table COLLATE NOCASE ORDER BY name");
        command.Parameters.AddWithValue("$table", table.Name);
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            result.Add(Trigger(table, reader.GetString(0)));
        }

        return result;
    }

    private static List<DatabaseObject> SchemaTriggers(SqliteConnection connection, SqliteTransaction? transaction, string schema)
    {
        using var command = Command(
            connection,
            transaction,
            $"SELECT g.name, t.name FROM {SqliteObjectId.Quote(schema)}.sqlite_schema AS g JOIN {SqliteObjectId.Quote(schema)}.sqlite_schema AS t " +
            "ON t.type = 'table' AND t.name = g.tbl_name COLLATE NOCASE WHERE g.type = 'trigger' ORDER BY g.name, t.name");
        using var reader = command.ExecuteReader();
        var result = new List<DatabaseObject>();
        while (reader.Read())
        {
            result.Add(Trigger(new SqliteObjectId(DatabaseObjectKind.Table, schema, null, reader.GetString(1)), reader.GetString(0)));
        }

        return result;
    }

    private static DatabaseObject Trigger(SqliteObjectId table, string name)
    {
        var id = new SqliteObjectId(DatabaseObjectKind.Trigger, table.Schema, null, name);
        var properties = new Dictionary<string, string?> { [DatabaseObject.TableProperty] = table.Name };
        return new DatabaseObject(id.Value, name, DatabaseObjectKind.Trigger, table.Value, table.Schema, null, null, null, null, properties);
    }

    private static List<DatabaseObject> ForeignKeys(SqliteConnection connection, SqliteTransaction? transaction, SqliteObjectId table)
    {
        using var command = Command(
            connection,
            transaction,
            "SELECT id, \"table\", \"from\" FROM pragma_foreign_key_list($table, $schema) ORDER BY id, seq");
        command.Parameters.AddWithValue("$table", table.Name);
        command.Parameters.AddWithValue("$schema", table.Schema);
        using var reader = command.ExecuteReader();
        var keys = new SortedDictionary<long, (string Target, List<string> Columns)>();
        while (reader.Read())
        {
            var key = reader.GetInt64(0);
            if (!keys.TryGetValue(key, out var found))
            {
                keys[key] = found = (reader.GetString(1), []);
            }

            found.Columns.Add(reader.GetString(2));
        }

        // SQLite keeps no name for them: they read as their columns and the referenced table.
        return [.. keys.Values.Select(k =>
        {
            var name = $"({string.Join(", ", k.Columns)}) → {k.Target}";
            var id = new SqliteObjectId(DatabaseObjectKind.Constraint, table.Schema, null, name);
            var properties = new Dictionary<string, string?> { [DatabaseObject.ConstraintTypeProperty] = "FK" };
            return new DatabaseObject(id.Value, name, DatabaseObjectKind.Constraint, table.Value, table.Schema, null, null, null, null, properties);
        })];
    }

    internal static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction, string text)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = text;
        return command;
    }
}
