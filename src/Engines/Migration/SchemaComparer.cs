using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>
/// Compares the desired structure with the current one (RF-MDA-042, ADR-MDA-026): tables and columns by name, keys, indexes and
/// foreign keys by structure (their names are not compared, since another dialect names them differently), no detection of
/// renames. The plan runs: drop foreign keys, indexes and constraints; drop and alter columns; drop tables; create tables
/// (referenced first); add columns; add keys, checks and indexes; add foreign keys.
/// </summary>
internal sealed class SchemaComparer
{
    private readonly List<SchemaDifference> _differences = [];
    private readonly List<ISchemaChange> _dropForeignKeys = [];
    private readonly List<ISchemaChange> _dropOthers = [];
    private readonly List<ISchemaChange> _dropColumns = [];
    private readonly List<ISchemaChange> _alterColumns = [];
    private bool _keepExtraTables;
    private readonly List<ISchemaChange> _dropTables = [];
    private readonly List<ISchemaChange> _createTables = [];
    private readonly List<ISchemaChange> _addColumns = [];
    private readonly List<ISchemaChange> _addOthers = [];
    private readonly List<ISchemaChange> _addForeignKeys = [];
    private readonly SchemaSnapshot _desired;
    private readonly SchemaSnapshot _current;
    private readonly bool _same;

    private SchemaComparer(SchemaSnapshot desired, SchemaSnapshot current)
    {
        _desired = desired;
        _current = current;
        _same = string.Equals(desired.Dialect, current.Dialect, StringComparison.Ordinal);
    }

    public static SchemaComparison Compare(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables = false)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(current);
        return new SchemaComparer(desired, current) { _keepExtraTables = keepExtraTables }.Run();
    }

    private static string Name(SchemaTable table) => table.Schema is null ? table.Name : table.Schema + "." + table.Name;

    private static string Same(IEnumerable<string> columns) => string.Join(",", columns.Select(c => c.ToLowerInvariant()));

    private void Add(SchemaDifferenceClass kind, string code, string target, string description, bool destructive = false) =>
        _differences.Add(new(kind, code, target, description, destructive));

    private SchemaComparison Run()
    {
        ReportReadWarnings();
        var desired = _desired.Tables.GroupBy(t => SchemaNormalizer.TableKey(_desired.Dialect, t.Schema, t.Name)).ToDictionary(g => g.Key, g => g.First());
        var current = _current.Tables.GroupBy(t => SchemaNormalizer.TableKey(_current.Dialect, t.Schema, t.Name)).ToDictionary(g => g.Key, g => g.First());

        var dropped = current.Where(p => !_keepExtraTables && !desired.ContainsKey(p.Key)).Select(p => p.Value).OrderBy(Name, StringComparer.Ordinal).ToList();
        var droppedKeys = dropped.Select(t => SchemaNormalizer.TableKey(_current.Dialect, t.Schema, t.Name)).ToHashSet(StringComparer.Ordinal);
        foreach (var table in dropped)
        {
            Add(SchemaDifferenceClass.Difference, "table.drop", Name(table), $"The table {Name(table)} is not in the desired structure and will be dropped.", destructive: true);
            foreach (var foreignKey in table.ForeignKeys.Where(f => f.ReferencedTable != table.Name
                && droppedKeys.Contains(SchemaNormalizer.TableKey(_current.Dialect, f.ReferencedSchema, f.ReferencedTable))))
            {
                _dropForeignKeys.Add(new DropForeignKeyChange(table, foreignKey));
            }
        }

        // Tables are dropped from the last created to the first, so the ones that refer to others go before them.
        foreach (var (table, _) in SchemaOrder.Order(dropped).AsEnumerable().Reverse())
        {
            _dropTables.Add(new DropTableChange(table));
        }

        var created = desired.Where(p => !current.ContainsKey(p.Key)).Select(p => p.Value).ToList();
        foreach (var (table, deferred) in SchemaOrder.Order(created))
        {
            Add(SchemaDifferenceClass.Difference, "table.add", Name(table), $"The table {Name(table)} does not exist and will be created.");
            _createTables.Add(new CreateTableChange(table, deferred));
            _addForeignKeys.AddRange(deferred.Select(f => new AddForeignKeyChange(table, f)));
        }

        foreach (var (key, wanted) in desired.Where(p => current.ContainsKey(p.Key)).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            CompareTable(wanted, current[key]);
        }

        var changes = new List<ISchemaChange>();
        changes.AddRange(_dropForeignKeys);
        changes.AddRange(_dropOthers);
        changes.AddRange(_dropColumns);
        changes.AddRange(_alterColumns);
        changes.AddRange(_dropTables);
        changes.AddRange(_createTables);
        changes.AddRange(_addColumns);
        changes.AddRange(_addOthers);
        changes.AddRange(_addForeignKeys);
        return new SchemaComparison(_differences, new SchemaChangePlan(changes, []));
    }

    private void ReportReadWarnings()
    {
        foreach (var (side, snapshot) in new[] { ("desired", _desired), ("current", _current) })
        {
            foreach (var warning in snapshot.Warnings)
            {
                Add(SchemaDifferenceClass.NotVerifiable, "compare.not_read", warning.Target ?? side, $"({side}) {warning.Message}");
            }
        }
    }

    private void CompareTable(SchemaTable desired, SchemaTable current)
    {
        var table = Name(desired);
        CompareColumns(desired, current, table);
        ComparePrimaryKey(desired, current, table);
        CompareUniques(desired, current, table);
        CompareIndexes(desired, current, table);
        CompareChecks(desired, current, table);
        CompareForeignKeys(desired, current, table);
    }

    private void CompareColumns(SchemaTable desired, SchemaTable current, string table)
    {
        var now = current.Columns.GroupBy(c => c.Name.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        var wanted = desired.Columns.GroupBy(c => c.Name.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        foreach (var column in current.Columns.Where(c => !wanted.ContainsKey(c.Name.ToLowerInvariant())))
        {
            Add(SchemaDifferenceClass.Difference, "column.drop", $"{table}.{column.Name}", $"The column {column.Name} is not in the desired structure and will be dropped.", destructive: true);
            _dropColumns.Add(new DropColumnChange(current, column));
        }

        foreach (var column in desired.Columns)
        {
            var target = $"{table}.{column.Name}";
            if (!now.TryGetValue(column.Name.ToLowerInvariant(), out var existing))
            {
                var risky = !column.IsNullable && column.DefaultValue is null && !column.IsIdentity;
                Add(SchemaDifferenceClass.Difference, "column.add", target,
                    risky ? $"The column {column.Name} will be added as NOT NULL without a default; it fails if the table has rows." : $"The column {column.Name} will be added.", risky);
                _addColumns.Add(new AddColumnChange(desired, column));
                continue;
            }

            var type = SchemaNormalizer.Type(column, existing, _same);
            var nullable = column.IsNullable != existing.IsNullable;
            var defaults = SchemaNormalizer.Default(column, existing, _same);
            if (type == Match.Unknown)
            {
                Add(SchemaDifferenceClass.NotVerifiable, "column.type_not_verifiable", target,
                    $"The type of {column.Name} ({column.NativeType} against {existing.NativeType}) cannot be compared across these dialects.");
            }

            if (defaults == Match.Unknown)
            {
                Add(SchemaDifferenceClass.NotVerifiable, "column.default_not_verifiable", target, $"The default of {column.Name} cannot be compared across these dialects.");
            }

            if (column.IsIdentity != existing.IsIdentity && _same)
            {
                Add(SchemaDifferenceClass.NotVerifiable, "column.identity_not_verifiable", target,
                    $"{column.Name} is {(column.IsIdentity ? "an identity column" : "not an identity column")} in the desired structure and {(existing.IsIdentity ? "is" : "is not")} now; a script cannot change that.");
            }

            if (type != Match.Different && !nullable && defaults != Match.Different)
            {
                continue;
            }

            var narrowing = type == Match.Different && !SchemaNormalizer.Widens(column, existing);
            var tightening = nullable && !column.IsNullable;
            var parts = new List<string>();
            if (type == Match.Different)
            {
                parts.Add($"type {existing.NativeType} to {column.NativeType}");
            }

            if (nullable)
            {
                parts.Add(column.IsNullable ? "to NULL" : "to NOT NULL");
            }

            if (defaults == Match.Different)
            {
                parts.Add($"default {existing.DefaultValue ?? "none"} to {column.DefaultValue ?? "none"}");
            }

            var destructive = narrowing || tightening;
            Add(SchemaDifferenceClass.Difference, "column.alter", target, $"The column {column.Name} changes: {string.Join("; ", parts)}.", destructive);
            _alterColumns.Add(new AlterColumnChange(desired, existing, column, destructive));
        }
    }

    private void ComparePrimaryKey(SchemaTable desired, SchemaTable current, string table)
    {
        var wanted = desired.PrimaryKey is { } w ? Same(w.Columns) : null;
        var now = current.PrimaryKey is { } n ? Same(n.Columns) : null;
        if (wanted == now)
        {
            return;
        }

        if (current.PrimaryKey is { } drop)
        {
            Add(SchemaDifferenceClass.Difference, "primary_key.drop", table, $"The primary key ({string.Join(", ", drop.Columns)}) will be dropped.", destructive: true);
            _dropOthers.Add(new DropPrimaryKeyChange(current, drop));
        }

        if (desired.PrimaryKey is { } add)
        {
            Add(SchemaDifferenceClass.Difference, "primary_key.add", table, $"The primary key ({string.Join(", ", add.Columns)}) will be added.");
            _addOthers.Add(new AddPrimaryKeyChange(desired, add));
        }
    }

    private void CompareUniques(SchemaTable desired, SchemaTable current, string table)
    {
        var wanted = desired.UniqueKeys.Select(u => Same(u.Columns)).ToHashSet(StringComparer.Ordinal);
        var now = current.UniqueKeys.Select(u => Same(u.Columns)).ToHashSet(StringComparer.Ordinal);
        foreach (var key in current.UniqueKeys.Where(u => !wanted.Contains(Same(u.Columns))))
        {
            Add(SchemaDifferenceClass.Difference, "unique.drop", table, $"The unique constraint ({string.Join(", ", key.Columns)}) will be dropped.", destructive: true);
            _dropOthers.Add(new DropUniqueChange(current, key));
        }

        foreach (var key in desired.UniqueKeys.Where(u => !now.Contains(Same(u.Columns))))
        {
            Add(SchemaDifferenceClass.Difference, "unique.add", table, $"The unique constraint ({string.Join(", ", key.Columns)}) will be added.");
            _addOthers.Add(new AddUniqueChange(desired, key));
        }
    }

    private static string IndexKey(SchemaIndex index) => (index.IsUnique ? "u:" : "i:") + Same(index.Columns);

    private void CompareIndexes(SchemaTable desired, SchemaTable current, string table)
    {
        var wanted = desired.Indexes.Select(IndexKey).ToHashSet(StringComparer.Ordinal);
        var now = current.Indexes.Select(IndexKey).ToHashSet(StringComparer.Ordinal);
        foreach (var index in current.Indexes.Where(i => !wanted.Contains(IndexKey(i))))
        {
            Add(SchemaDifferenceClass.Difference, "index.drop", $"{table}.{index.Name}", $"The index {index.Name} will be dropped.", destructive: true);
            _dropOthers.Add(new DropIndexChange(current, index));
        }

        foreach (var index in desired.Indexes.Where(i => !now.Contains(IndexKey(i))))
        {
            Add(SchemaDifferenceClass.Difference, "index.add", $"{table}.{index.Name}", $"The {(index.IsUnique ? "unique " : string.Empty)}index {index.Name} will be created.");
            _addOthers.Add(new CreateIndexChange(desired, index));
        }
    }

    private void CompareChecks(SchemaTable desired, SchemaTable current, string table)
    {
        if (!_same)
        {
            if (desired.Checks.Count + current.Checks.Count > 0)
            {
                Add(SchemaDifferenceClass.NotVerifiable, "check.not_verifiable", table, "Check constraints are not compared across different dialects.");
            }

            return;
        }

        var wanted = desired.Checks.Select(c => SchemaNormalizer.Expression(c.Expression)).ToHashSet(StringComparer.Ordinal);
        var now = current.Checks.Select(c => SchemaNormalizer.Expression(c.Expression)).ToHashSet(StringComparer.Ordinal);
        foreach (var check in current.Checks.Where(c => !wanted.Contains(SchemaNormalizer.Expression(c.Expression))))
        {
            Add(SchemaDifferenceClass.Difference, "check.drop", $"{table}.{check.Name}", $"The check {check.Name} will be dropped.", destructive: true);
            _dropOthers.Add(new DropCheckChange(current, check));
        }

        foreach (var check in desired.Checks.Where(c => !now.Contains(SchemaNormalizer.Expression(c.Expression))))
        {
            Add(SchemaDifferenceClass.Difference, "check.add", $"{table}.{check.Name}", $"The check {check.Name} ({check.Expression}) will be added; it fails if a row breaks it.");
            _addOthers.Add(new AddCheckChange(desired, check));
        }
    }

    private static string ForeignKeyKey(string dialect, SchemaForeignKey f) =>
        string.Join("|", Same(f.Columns), SchemaNormalizer.TableKey(dialect, f.ReferencedSchema, f.ReferencedTable), Same(f.ReferencedColumns),
            SchemaNormalizer.Action(f.OnDelete), SchemaNormalizer.Action(f.OnUpdate));

    private void CompareForeignKeys(SchemaTable desired, SchemaTable current, string table)
    {
        var wanted = desired.ForeignKeys.Select(f => ForeignKeyKey(_desired.Dialect, f)).ToHashSet(StringComparer.Ordinal);
        var now = current.ForeignKeys.Select(f => ForeignKeyKey(_current.Dialect, f)).ToHashSet(StringComparer.Ordinal);
        foreach (var foreignKey in current.ForeignKeys.Where(f => !wanted.Contains(ForeignKeyKey(_current.Dialect, f))))
        {
            Add(SchemaDifferenceClass.Difference, "foreign_key.drop", $"{table}.{foreignKey.Name}", $"The foreign key {foreignKey.Name} ({string.Join(", ", foreignKey.Columns)} to {foreignKey.ReferencedTable}) will be dropped.", destructive: true);
            _dropForeignKeys.Add(new DropForeignKeyChange(current, foreignKey));
        }

        foreach (var foreignKey in desired.ForeignKeys.Where(f => !now.Contains(ForeignKeyKey(_desired.Dialect, f))))
        {
            Add(SchemaDifferenceClass.Difference, "foreign_key.add", $"{table}.{foreignKey.Name}", $"The foreign key {foreignKey.Name} ({string.Join(", ", foreignKey.Columns)} to {foreignKey.ReferencedTable}) will be added.");
            _addForeignKeys.Add(new AddForeignKeyChange(desired, foreignKey));
        }
    }
}
