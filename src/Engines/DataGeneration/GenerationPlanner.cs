using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.DataGeneration;

/// <summary>
/// The plan of a batch (ADR-MDA-077): an empty referenced table is included (or its optional key left NULL), quantities are
/// proposed and capped to what unique keys allow, tables are ordered by their foreign keys, cycles and self references are
/// written in rounds, and what has no solution is blocked with its reason. Three rules never change: a foreign key only gets
/// a key that exists or is of a generated row, no constraint is turned off, and no existing row is changed.
/// </summary>
internal sealed class GenerationPlanner(IValueGeneratorCatalog catalog) : IGenerationPlanner
{
    public GenerationPlan Plan(SchemaSnapshot schema, IReadOnlyList<GenerationTableChoice> choices, IReadOnlyDictionary<string, long> rowCounts)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(rowCounts);
        return new Run(catalog, schema, choices, rowCounts).Plan();
    }

    private static string KeyOf(SchemaTable table) => SchemaOrder.Key(table.Schema, table.Name);

    private static string ParentOf(SchemaForeignKey key) => SchemaOrder.Key(key.ReferencedSchema, key.ReferencedTable);

    private sealed class Run(
        IValueGeneratorCatalog catalog,
        SchemaSnapshot schema,
        IReadOnlyList<GenerationTableChoice> choices,
        IReadOnlyDictionary<string, long> rowCounts)
    {
        private readonly Dictionary<string, SchemaTable> _tables = schema.Tables.ToDictionary(KeyOf, StringComparer.Ordinal);
        private readonly Dictionary<string, GenerationTableChoice> _choices =
            choices.GroupBy(c => SchemaOrder.Key(c.Schema, c.Name), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        private readonly Dictionary<string, GenerationNote> _blocked = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<GenerationNote>> _notes = new(StringComparer.Ordinal);

        // Tables of the batch, and which table brought each included one.
        private readonly Dictionary<string, string?> _batch = new(StringComparer.Ordinal);
        private IReadOnlyList<(SchemaTable Table, IReadOnlySet<SchemaForeignKey> Deferred)> _order = [];
        private readonly Dictionary<string, HashSet<SchemaForeignKey>> _rounds = new(StringComparer.Ordinal);
        private readonly HashSet<string> _selfFirst = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _rows = new(StringComparer.Ordinal);

        private long Count(string table) => rowCounts.TryGetValue(table, out var count) ? count : -1;

        public GenerationPlan Plan()
        {
            foreach (var (key, choice) in _choices)
            {
                if (choice.Chosen && !choice.Excluded && !_tables.ContainsKey(key))
                {
                    _blocked[key] = new GenerationNote("blocked.table_missing", key);
                }
            }

            // Blocking a table may block or drop others, so the batch is built again until nothing new is blocked.
            int before;
            do
            {
                before = _blocked.Count;
                Collect();
                if (_blocked.Count == before)
                {
                    Order();
                }
            }
            while (_blocked.Count != before);

            Quantities();
            return Build();
        }

        private void Collect()
        {
            _batch.Clear();
            var queue = new Queue<string>();
            foreach (var (key, choice) in _choices.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                if (choice.Chosen && !choice.Excluded && _tables.ContainsKey(key) && !_blocked.ContainsKey(key))
                {
                    _batch[key] = null;
                    queue.Enqueue(key);
                }
            }

            while (queue.TryDequeue(out var key))
            {
                var table = _tables[key];
                if (CheckTable(table) is { } problem)
                {
                    _blocked[key] = problem;
                    continue;
                }

                foreach (var foreignKey in table.ForeignKeys)
                {
                    var parent = ParentOf(foreignKey);
                    if (parent == key || SchemaOrder.IsOptional(table, foreignKey))
                    {
                        continue;
                    }

                    if (!_tables.ContainsKey(parent) || Count(parent) < 0)
                    {
                        _blocked[key] = new GenerationNote("blocked.reference_unreadable", parent);
                    }
                    else if (Count(parent) == 0)
                    {
                        if (_choices.TryGetValue(parent, out var choice) && choice.Excluded)
                        {
                            _blocked[key] = new GenerationNote("blocked.reference_excluded", parent);
                        }
                        else if (_blocked.ContainsKey(parent))
                        {
                            _blocked[key] = new GenerationNote("blocked.depends_on", parent);
                        }
                        else if (!_batch.ContainsKey(parent))
                        {
                            _batch[parent] = key;
                            queue.Enqueue(parent);
                        }
                    }
                }
            }

            foreach (var key in _batch.Keys.Where(_blocked.ContainsKey).ToList())
            {
                _batch.Remove(key);
            }
        }

        private GenerationNote? CheckTable(SchemaTable table)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var column in table.ForeignKeys.SelectMany(f => f.Columns))
            {
                if (!seen.Add(column))
                {
                    return new GenerationNote("blocked.fk_overlap", column);
                }

                // A key the server gives cannot take the key of another table.
                if (table.Columns.Any(c => c.Name == column && c.IsIdentity))
                {
                    return new GenerationNote("blocked.column_no_generator", column);
                }
            }

            foreach (var column in Columns(table))
            {
                var source = table.Columns.First(c => c.Name == column.Name);
                var required = !source.IsNullable && source.DefaultValue is null && !source.IsIdentity && column.ReferencedTable is null;
                if (required && column.Generator is null or GeneratorIds.Skip)
                {
                    return new GenerationNote("blocked.column_no_generator", column.Name);
                }

                if (column.Generator == GeneratorIds.List && string.IsNullOrWhiteSpace(column.Argument)
                    && ColumnShapes.EnumValues(source.NativeType).Count == 0)
                {
                    return new GenerationNote("blocked.list_empty", column.Name);
                }
            }

            return null;
        }

        private IReadOnlyList<GenerationColumnPlan> Columns(SchemaTable table)
        {
            var choice = _choices.GetValueOrDefault(KeyOf(table));
            return [.. table.Columns.Select(column =>
            {
                var chosen = choice?.Columns?.FirstOrDefault(c => c.Column == column.Name);
                var foreignKey = table.ForeignKeys.FirstOrDefault(f => f.Columns.Contains(column.Name, StringComparer.Ordinal));
                var nullPercent = column.IsNullable ? Math.Clamp(chosen?.NullPercent ?? 0, 0, 100) : 0;
                if (column.IsIdentity || foreignKey is not null)
                {
                    return new GenerationColumnPlan(
                        column.Name, column.NativeType, null, [], column.IsIdentity ? 0 : nullPercent, null, column.IsNullable, column.IsIdentity,
                        column.IsIdentity || foreignKey is null ? null : ParentOf(foreignKey));
                }

                IReadOnlyList<string> fitting = catalog.GeneratorsFor(schema.Dialect, column);
                var optional = column.IsNullable || column.DefaultValue is not null;
                if (optional)
                {
                    fitting = [.. fitting, GeneratorIds.Skip];
                }

                var generator = chosen?.GeneratorId is { } wanted && fitting.Contains(wanted)
                    ? wanted
                    : catalog.Suggest(schema.Dialect, column) ?? (optional ? GeneratorIds.Skip : null);
                return new GenerationColumnPlan(column.Name, column.NativeType, generator, fitting, nullPercent, chosen?.Argument, column.IsNullable, false, null);
            })];
        }

        private void Order()
        {
            var tables = _batch.Keys.Select(k => _tables[k]).ToList();
            _order = SchemaOrder.Order(tables, (_, f) => Count(ParentOf(f)) > 0);
            _rounds.Clear();
            _selfFirst.Clear();
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (table, _) in _order)
            {
                var key = KeyOf(table);
                foreach (var foreignKey in table.ForeignKeys)
                {
                    var parent = ParentOf(foreignKey);
                    if (!_batch.ContainsKey(parent) || Count(parent) > 0 || (parent != key && written.Contains(parent)))
                    {
                        continue;
                    }

                    if (SchemaOrder.IsOptional(table, foreignKey))
                    {
                        (_rounds.TryGetValue(key, out var set) ? set : _rounds[key] = []).Add(foreignKey);
                    }
                    else if (parent == key)
                    {
                        // The first row may point at itself, when the application knows its key before writing it.
                        if (foreignKey.ReferencedColumns.Any(c => table.Columns.Any(t => t.Name == c && t.IsIdentity)))
                        {
                            _blocked[key] = new GenerationNote("blocked.self_identity", key);
                        }
                        else
                        {
                            _selfFirst.Add(key);
                        }
                    }
                    else
                    {
                        _blocked[key] = new GenerationNote("blocked.cycle_mandatory", parent);
                    }
                }

                written.Add(key);
            }
        }

        private void Quantities()
        {
            _rows.Clear();
            _notes.Clear();
            foreach (var key in _batch.Keys)
            {
                if (_batch[key] is null)
                {
                    _rows[key] = Math.Clamp(_choices[key].Rows ?? GenerationLimits.DefaultRows, 1, GenerationLimits.MaxRows);
                }
            }

            // Children first: the rows of an included table follow the rows that use it.
            foreach (var (table, _) in _order.Reverse())
            {
                var key = KeyOf(table);
                if (_batch[key] is null)
                {
                    continue;
                }

                if (_choices.GetValueOrDefault(key)?.Rows is { } wanted)
                {
                    _rows[key] = Math.Clamp(wanted, 1, GenerationLimits.MaxRows);
                    continue;
                }

                var proposal = 10;
                foreach (var child in _batch.Keys.Where(c => c != key))
                {
                    foreach (var foreignKey in _tables[child].ForeignKeys.Where(f => ParentOf(f) == key))
                    {
                        var childRows = _rows.GetValueOrDefault(child, GenerationLimits.DefaultRows);
                        proposal = Math.Max(proposal, IsOneToOne(_tables[child], foreignKey) ? childRows : Math.Clamp(childRows / 10, 10, 10_000));
                    }
                }

                _rows[key] = proposal;
            }

            foreach (var (table, _) in _order)
            {
                Cap(table);
            }
        }

        private static IEnumerable<IReadOnlyList<string>> UniqueSets(SchemaTable table) =>
            (table.PrimaryKey is { } primary ? [primary.Columns] : Array.Empty<IReadOnlyList<string>>())
            .Concat(table.UniqueKeys.Select(k => k.Columns))
            .Concat(table.Indexes.Where(i => i.IsUnique).Select(i => i.Columns));

        private static bool IsOneToOne(SchemaTable table, SchemaForeignKey foreignKey) =>
            UniqueSets(table).Any(u => u.All(c => foreignKey.Columns.Contains(c, StringComparer.Ordinal)));

        private void Note(string key, GenerationNote note) => (_notes.TryGetValue(key, out var list) ? list : _notes[key] = []).Add(note);

        // What unique keys allow: the combinations of the referenced keys, or the values a column can still take.
        private void Cap(SchemaTable table)
        {
            var key = KeyOf(table);
            var rows = _rows[key];
            var existing = Math.Max(0, Count(key));
            var capacity = long.MaxValue;
            foreach (var set in UniqueSets(table))
            {
                if (set.Any(c => table.Columns.Any(t => t.Name == c && t.IsIdentity)))
                {
                    continue;
                }

                var keys = table.ForeignKeys.Where(f => f.Columns.Any(c => set.Contains(c, StringComparer.Ordinal))).ToList();
                if (set.All(c => keys.Any(f => f.Columns.Contains(c, StringComparer.Ordinal))))
                {
                    // A table that refers to itself grows as it is written: nothing to cap there.
                    if (keys.Any(f => ParentOf(f) == key))
                    {
                        continue;
                    }

                    long combinations = 1;
                    foreach (var foreignKey in keys)
                    {
                        var parent = ParentOf(foreignKey);
                        var available = Math.Max(0, Count(parent)) + (_batch.ContainsKey(parent) ? _rows.GetValueOrDefault(parent) : 0);
                        combinations = available == 0 ? 0 : combinations > long.MaxValue / available ? long.MaxValue : combinations * available;
                    }

                    var free = combinations == long.MaxValue ? long.MaxValue : Math.Max(0, combinations - existing);

                    // One to one with a table of the batch that the application included: that one grows.
                    if (free < rows && keys.Count == 1 && _batch.GetValueOrDefault(ParentOf(keys[0])) is not null
                        && _choices.GetValueOrDefault(ParentOf(keys[0]))?.Rows is null)
                    {
                        _rows[ParentOf(keys[0])] += (int)(rows - free);
                        free = rows;
                    }

                    // Optional keys may be left NULL, which no unique key counts.
                    if (keys.Any(f => !SchemaOrder.IsOptional(table, f)))
                    {
                        capacity = Math.Min(capacity, free);
                    }
                }
                else if (set.Select(c => table.Columns.First(t => t.Name == c)).FirstOrDefault(c => !table.ForeignKeys.Any(f => f.Columns.Contains(c.Name, StringComparer.Ordinal))) is { } column)
                {
                    capacity = Math.Min(capacity, ColumnShapes.UniqueCapacity(schema.Dialect, column, existing + 1));
                }
            }

            if (capacity >= rows)
            {
                return;
            }

            if (capacity == 0)
            {
                _blocked[key] = new GenerationNote("blocked.capacity", key);
                _rows[key] = 0;
                return;
            }

            _rows[key] = (int)capacity;
            Note(key, new GenerationNote("rows.reduced"));
        }

        private GenerationPlan Build()
        {
            // A table that lost its last possible row takes with it the ones that needed it.
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var key in _batch.Keys.Where(k => !_blocked.ContainsKey(k)).ToList())
                {
                    var table = _tables[key];
                    var lost = table.ForeignKeys.FirstOrDefault(f => !SchemaOrder.IsOptional(table, f) && ParentOf(f) != key
                        && Count(ParentOf(f)) == 0 && _blocked.ContainsKey(ParentOf(f)));
                    if (lost is not null)
                    {
                        _blocked[key] = new GenerationNote("blocked.depends_on", ParentOf(lost));
                        changed = true;
                    }
                }
            }

            var live = _order.Select(o => o.Table).Where(t => !_blocked.ContainsKey(KeyOf(t))).ToList();
            var groups = Groups(live);
            var plans = new List<GenerationTablePlan>();
            var steps = new List<GenerationStep>();
            foreach (var group in groups.Select((tables, index) => (Tables: tables, Index: index + 1)))
            {
                var later = new List<GenerationStep>();
                foreach (var table in group.Tables)
                {
                    var key = KeyOf(table);
                    var nulled = new List<int>();
                    var round = new List<int>();
                    for (var i = 0; i < table.ForeignKeys.Count; i++)
                    {
                        var foreignKey = table.ForeignKeys[i];
                        var parent = ParentOf(foreignKey);
                        var written = live.Any(t => KeyOf(t) == parent);
                        if (Count(parent) <= 0 && !written)
                        {
                            nulled.Add(i);
                            Note(key, new GenerationNote("fk.nulled", string.Join(", ", foreignKey.Columns)));
                        }
                        else if (_rounds.TryGetValue(key, out var set) && set.Contains(foreignKey))
                        {
                            round.Add(i);
                        }
                    }

                    var rows = _rows[key];
                    if (round.Count > 0)
                    {
                        var first = (rows + 1) / 2;
                        steps.Add(new GenerationStep(key, first, [.. nulled, .. round]));
                        if (rows > first)
                        {
                            later.Add(new GenerationStep(key, rows - first, nulled));
                        }

                        Note(key, new GenerationNote("rounds"));
                    }
                    else
                    {
                        steps.Add(new GenerationStep(key, rows, nulled));
                    }

                    if (_selfFirst.Contains(key))
                    {
                        Note(key, new GenerationNote("self.first_row"));
                    }

                    plans.Add(TablePlan(table, rows, group.Index, null));
                }

                steps.AddRange(later);
            }

            var group0 = groups.Count;
            foreach (var (key, note) in _blocked.OrderBy(b => b.Key, StringComparer.Ordinal))
            {
                if (_tables.TryGetValue(key, out var table))
                {
                    plans.Add(TablePlan(table, 0, ++group0, note));
                }
            }

            foreach (var (key, choice) in _choices)
            {
                if (choice.Excluded && !_blocked.ContainsKey(key) && _tables.TryGetValue(key, out var table))
                {
                    plans.Add(TablePlan(table, 0, ++group0, new GenerationNote("blocked.excluded", key)));
                }
            }

            return new GenerationPlan(plans, steps, [.. _selfFirst.Where(k => !_blocked.ContainsKey(k)).Order(StringComparer.Ordinal)]);
        }

        private GenerationTablePlan TablePlan(SchemaTable table, int rows, int group, GenerationNote? blocked)
        {
            var key = KeyOf(table);
            var columns = Columns(table);
            var notes = new List<GenerationNote>(_notes.GetValueOrDefault(key) ?? []);
            if (table.Checks.Count > 0)
            {
                notes.Add(new GenerationNote("check.not_read"));
            }

            if (columns.Any(c => c.Generator == GeneratorIds.Phone))
            {
                notes.Add(new GenerationNote("phone.real"));
            }

            var includedBy = _batch.GetValueOrDefault(key);
            var chosen = _choices.GetValueOrDefault(key) is { Chosen: true };
            return new GenerationTablePlan(table.Schema, table.Name, rows, chosen, includedBy, group, blocked, columns, notes);
        }

        // Tables linked by foreign keys, in the order of writing: one transaction each.
        private List<List<SchemaTable>> Groups(List<SchemaTable> tables)
        {
            var parents = tables.ToDictionary(KeyOf, KeyOf, StringComparer.Ordinal);
            string Root(string key) => parents[key] == key ? key : parents[key] = Root(parents[key]);
            foreach (var table in tables)
            {
                foreach (var parent in table.ForeignKeys.Select(ParentOf).Where(parents.ContainsKey))
                {
                    parents[Root(KeyOf(table))] = Root(parent);
                }
            }

            return [.. tables.GroupBy(t => Root(KeyOf(t))).Select(g => g.ToList())];
        }
    }
}
