using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// The edit commands of the relational connectors, per dialect (ADR-MDA-018). Values are always parameters; the table
/// comes from the object ID and the columns from the target's list.
/// </summary>
public sealed class RelationalEditBuilder(BrowseDialect dialect) : IDataEditProvider
{
    /// <inheritdoc />
    public (DatabaseCommand? Before, DatabaseCommand? After) BuildIdentityCommands(DataEditTarget target, string column)
    {
        var table = Table(target, null);
        if (table.IsFailure)
        {
            return (null, null);
        }

        static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), null, false);
        if (ReferenceEquals(dialect, BrowseDialect.SqlServer))
        {
            return (Command($"SET IDENTITY_INSERT {table.Value} ON"), Command($"SET IDENTITY_INSERT {table.Value} OFF"));
        }

        if (!ReferenceEquals(dialect, BrowseDialect.PostgreSql))
        {
            return (null, null);
        }

        // The sequence does not move by itself when the values are given.
        var quoted = dialect.Quote(column);
        return (null, Command(
            $"SELECT setval(pg_get_serial_sequence('{table.Value.Replace("'", "''", StringComparison.Ordinal)}', '{column.Replace("'", "''", StringComparison.Ordinal)}'), MAX({quoted})) FROM {table.Value} HAVING MAX({quoted}) IS NOT NULL"));
    }

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildUpdate(
        DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key, IReadOnlyList<EditValue>? expected = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(key);
        var table = Table(target, key.Count);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        var parameters = new Dictionary<string, object?>();
        var set = new List<string>();
        // A key column may change too (ADR-MDA-094): the WHERE still names the row by the key it had when read.
        foreach (var value in values)
        {
            var column = Column(target, value.Column, allowKey: true);
            if (column.IsFailure)
            {
                return column.Error!;
            }

            set.Add($"{column.Value} = {Value(parameters, value.Value)}");
        }

        if (set.Count == 0)
        {
            return Error.Validation("edit.nothing_to_update", "The update has no column to change.");
        }

        var text = new StringBuilder("UPDATE ").Append(table.Value).Append(" SET ").AppendJoin(", ", set);
        AppendWhere(text, target, key, parameters);
        foreach (var value in expected ?? [])
        {
            var column = Column(target, value.Column, allowKey: true);
            if (column.IsFailure)
            {
                return column.Error!;
            }

            text.Append(" AND ").Append(column.Value)
                .Append(value.Value is null ? " IS NULL" : " = " + Parameter(parameters, value.Value));
        }

        return new DatabaseCommand(text.ToString(), parameters, null, false);
    }

    /// <inheritdoc />
    public bool CanCompare(string dataType)
    {
        ArgumentNullException.ThrowIfNull(dataType);
        return ReferenceEquals(dialect, BrowseDialect.SqlServer) ? !dataType.Equals("text", StringComparison.OrdinalIgnoreCase)
            : ReferenceEquals(dialect, BrowseDialect.PostgreSql) ? !dataType.Equals("money", StringComparison.OrdinalIgnoreCase)
            : !ReferenceEquals(dialect, BrowseDialect.Oracle) || !dataType.StartsWith("LONG", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var table = Table(target, null);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        if (values.Count == 0)
        {
            return Error.Validation("edit.empty_insert", "The new row has no value.");
        }

        var parameters = new Dictionary<string, object?>();
        var names = new List<string>();
        var marks = new List<string>();
        foreach (var value in values)
        {
            var column = Column(target, value.Column, allowKey: true);
            if (column.IsFailure)
            {
                return column.Error!;
            }

            names.Add(column.Value);
            marks.Add(Value(parameters, value.Value));
        }

        var text = $"INSERT INTO {table.Value} ({string.Join(", ", names)}) VALUES ({string.Join(", ", marks)})";
        return new DatabaseCommand(text, parameters, null, false);
    }

    /// <inheritdoc />
    public int MaxRowsPerInsert(int columnCount) =>
        Math.Clamp(dialect.MaxInsertParameters / Math.Max(1, columnCount), 1, dialect.MaxInsertRows);

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildInsertBatch(
        DataEditTarget target, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        var table = Table(target, null);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        if (columns.Count == 0 || rows.Count == 0 || rows.Count > MaxRowsPerInsert(columns.Count) || rows.Any(r => r.Count != columns.Count))
        {
            return Error.Validation("edit.batch_invalid", "The rows do not fit one INSERT.");
        }

        var names = new List<string>(columns.Count);
        foreach (var name in columns)
        {
            var column = Column(target, name, allowKey: true);
            if (column.IsFailure)
            {
                return column.Error!;
            }

            names.Add(column.Value);
        }

        var parameters = new Dictionary<string, object?>();
        var text = new StringBuilder("INSERT INTO ").Append(table.Value).Append(" (").AppendJoin(", ", names).Append(") VALUES ");
        for (var r = 0; r < rows.Count; r++)
        {
            text.Append(r == 0 ? "(" : ", (");
            for (var c = 0; c < columns.Count; c++)
            {
                text.Append(c == 0 ? string.Empty : ", ").Append(Value(parameters, rows[r][c]));
            }

            text.Append(')');
        }

        return new DatabaseCommand(text.ToString(), parameters, null, false);
    }

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var table = Table(target, key.Count);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        var parameters = new Dictionary<string, object?>();
        var text = new StringBuilder("DELETE FROM ").Append(table.Value);
        AppendWhere(text, target, key, parameters);
        return new DatabaseCommand(text.ToString(), parameters, null, false);
    }

    private Result<string> Table(DataEditTarget target, int? keyCount)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!RelationalObjectId.TryParse(target.ObjectId, out var id) || id.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("edit.object_invalid", "Only tables can be edited.");
        }

        if (keyCount is { } count && (target.KeyColumns.Count == 0 || target.KeyColumns.Count != count))
        {
            return Error.Validation("edit.key_invalid", "The row key does not match the primary key.");
        }

        return string.Join('.', id.Parts.Select(dialect.Quote));
    }

    private Result<string> Column(DataEditTarget target, string name, bool allowKey)
    {
        if (!target.Columns.Contains(name, StringComparer.Ordinal))
        {
            return Error.Validation("edit.column_unknown", "A change names a column the table does not have.");
        }

        if (!allowKey && target.KeyColumns.Contains(name, StringComparer.Ordinal))
        {
            return Error.Validation("edit.key_not_editable", "A primary key column cannot be changed; delete the row and insert it again.");
        }

        return dialect.Quote(name);
    }

    private void AppendWhere(StringBuilder text, DataEditTarget target, IReadOnlyList<object?> key, Dictionary<string, object?> parameters)
    {
        text.Append(" WHERE ");
        for (var i = 0; i < target.KeyColumns.Count; i++)
        {
            if (i > 0)
            {
                text.Append(" AND ");
            }

            // A key column is never null (primary key), so a plain comparison finds exactly its row.
            text.Append(dialect.Quote(target.KeyColumns[i])).Append(" = ").Append(Parameter(parameters, key[i]));
        }
    }

    // SQL Server types a NULL parameter as text and refuses it in a binary column: there it is written as NULL.
    private string Value(Dictionary<string, object?> parameters, object? value) =>
        value is null && ReferenceEquals(dialect, BrowseDialect.SqlServer) ? "NULL" : Parameter(parameters, value);

    private string Parameter(Dictionary<string, object?> parameters, object? value)
    {
        var name = "p" + parameters.Count.ToString(CultureInfo.InvariantCulture);
        parameters[name] = value;
        return dialect.ParameterPrefix + name;
    }
}
