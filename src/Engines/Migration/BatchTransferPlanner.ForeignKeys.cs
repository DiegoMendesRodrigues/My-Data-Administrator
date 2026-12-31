using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Engines.Migration;

// Foreign keys, and the units and order they impose.
internal sealed partial class BatchTransferPlanner
{
    private sealed partial class Run
    {
        private async Task ForeignKeysAsync(Draft draft)
        {
            foreach (var key in draft.Source.ForeignKeys)
            {
                var label = key.Name ?? $"FOREIGN KEY ({string.Join(", ", key.Columns)})";
                var definition = $"({string.Join(", ", key.Columns)}) REFERENCES {SchemaOrder.Key(key.ReferencedSchema, key.ReferencedTable)} ({string.Join(", ", key.ReferencedColumns)}) ON DELETE {key.OnDelete} ON UPDATE {key.OnUpdate}";
                void Without(string why) => Add(draft, "fk.no_equivalent", SolutionState.NoEquivalent, label, why + " The foreign key is not recreated.", definition);

                if (Dropped(draft, key))
                {
                    Without("The rows of the source break it.");
                    continue;
                }

                if (!Has(draft, key.Columns))
                {
                    Without("It uses a column that is not transferred.");
                    continue;
                }

                var source = SourceTable(key.ReferencedSchema, key.ReferencedTable);
                var parent = source is null ? null : _drafts.FirstOrDefault(d => ReferenceEquals(d.Source, source));
                string? schema;
                string name;
                if (parent is { Blocked: null })
                {
                    var declared = parent.Existing is { } existing
                        ? HasKey(existing, key.ReferencedColumns)
                        : (parent.PrimaryKey is { } p && SameSet(p.Columns, key.ReferencedColumns))
                            || parent.Uniques.Any(u => SameSet(u.Columns, key.ReferencedColumns))
                            || parent.Indexes.Any(i => i.Index.IsUnique && !i.SkipNulls && SameSet(i.Index.Columns, key.ReferencedColumns));
                    if (!declared)
                    {
                        Without("The referenced columns are not unique in the target.");
                        continue;
                    }

                    (schema, name) = (parent.Schema, parent.Name);
                }
                else if (source is not null && ReferencedInTarget(source, key) is { } found)
                {
                    (schema, name) = (found.Schema, found.Name);
                }
                else
                {
                    Without("The referenced table is not transferred and the target does not have it.");
                    continue;
                }

                var skip = false;
                if (source is not null)
                {
                    var orphans = await probe(new SchemaProbe(SchemaProbeKind.OrphanRows, draft.Source, key.Columns, source.Schema, source.Name, key.ReferencedColumns), cancellationToken)
                        .ConfigureAwait(false);
                    if (orphans is null)
                    {
                        Add(draft, "fk.not_verified", SolutionState.Adapted, label, "Rows without a parent could not be checked; if there are any, the table is undone.");
                    }
                    else if (orphans > 0 && CanSkipExisting)
                    {
                        skip = true;
                        Add(draft, "fk.not_validated", SolutionState.Adapted, label, $"{orphans} row(s) have no parent: the key holds for new writes only, and the rows stay as they are.", number: orphans);
                    }
                    else if (orphans > 0)
                    {
                        Add(draft, "fk.orphans", SolutionState.NoEquivalent, label, $"{orphans} row(s) have no parent. The foreign key is not recreated.", definition, orphans);
                        continue;
                    }
                }

                var planned = key with { Name = Unique(draft, SameDialect ? key.Name : null, "foreign key"), ReferencedSchema = schema, ReferencedTable = name };
                draft.ForeignKeys.Add(planned);
                if (skip)
                {
                    draft.SkipExisting.Add(planned);
                }
            }
        }

        // SQL Server refuses a cycle of cascading actions, and two cascading paths to the same table.
        private void CascadePaths()
        {
            var edges = input.Target.Tables
                .SelectMany(t => t.ForeignKeys.Where(Cascades).Select(f => (Parent: SchemaOrder.Key(f.ReferencedSchema, f.ReferencedTable), Child: SchemaOrder.Key(t.Schema, t.Name))))
                .ToList();

            HashSet<string> Reach(string start, bool down)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
                var queue = new Queue<string>([start]);
                while (queue.TryDequeue(out var node))
                {
                    foreach (var (parent, child) in edges)
                    {
                        var (from, to) = down ? (parent, child) : (child, parent);
                        if (from.Equals(node, StringComparison.OrdinalIgnoreCase) && seen.Add(to))
                        {
                            queue.Enqueue(to);
                        }
                    }
                }

                return seen;
            }

            foreach (var draft in _drafts.Where(d => d.Blocked is null))
            {
                for (var i = 0; i < draft.ForeignKeys.Count; i++)
                {
                    var key = draft.ForeignKeys[i];
                    if (!Cascades(key))
                    {
                        continue;
                    }

                    var parent = SchemaOrder.Key(key.ReferencedSchema, key.ReferencedTable);
                    var above = Reach(parent, down: false);
                    var below = Reach(draft.Key, down: true);
                    if (!below.Contains(parent) && !above.Any(a => below.Overlaps(Reach(a, down: true))))
                    {
                        edges.Add((parent, draft.Key));
                        continue;
                    }

                    var flat = key with { OnDelete = "NO ACTION", OnUpdate = "NO ACTION" };
                    draft.ForeignKeys[i] = flat;
                    if (draft.SkipExisting.Remove(key))
                    {
                        draft.SkipExisting.Add(flat);
                    }

                    Add(draft, "fk.no_action", SolutionState.Adapted, key.Name ?? string.Join(", ", key.Columns),
                        "SQL Server does not accept this cascade (cycle or several paths): the key stays with NO ACTION, and the cascade is refused.");
                }
            }

            static bool Cascades(SchemaForeignKey key) => Acts(key.OnDelete) || Acts(key.OnUpdate);
            static bool Acts(string action) => action is "CASCADE" or "SET NULL" or "SET DEFAULT";
        }

        private List<IReadOnlyList<BatchPlannedTable>> Units()
        {
            var live = _drafts.Where(d => d.Blocked is null).ToList();
            var byKey = live.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);
            var needs = live.ToDictionary(d => d, d => (d.Existing?.ForeignKeys ?? (IReadOnlyList<SchemaForeignKey>)d.ForeignKeys)
                .Select(f => byKey.GetValueOrDefault(SchemaOrder.Key(f.ReferencedSchema, f.ReferencedTable)))
                .Where(p => p is not null && p != d).Select(p => p!).Distinct().ToList());

            // Tarjan: the components come out with the referenced tables first.
            var index = new Dictionary<Draft, int>();
            var low = new Dictionary<Draft, int>();
            var stack = new Stack<Draft>();
            var onStack = new HashSet<Draft>();
            var components = new List<List<Draft>>();
            void Visit(Draft draft)
            {
                index[draft] = low[draft] = index.Count;
                stack.Push(draft);
                onStack.Add(draft);
                foreach (var next in needs[draft])
                {
                    if (!index.TryGetValue(next, out var reached))
                    {
                        Visit(next);
                        low[draft] = Math.Min(low[draft], low[next]);
                    }
                    else if (onStack.Contains(next))
                    {
                        low[draft] = Math.Min(low[draft], reached);
                    }
                }

                if (low[draft] != index[draft])
                {
                    return;
                }

                var component = new List<Draft>();
                Draft member;
                do
                {
                    member = stack.Pop();
                    onStack.Remove(member);
                    component.Add(member);
                }
                while (member != draft);
                components.Add(component);
            }

            foreach (var draft in live.Where(d => !index.ContainsKey(d)))
            {
                Visit(draft);
            }

            var units = new List<IReadOnlyList<BatchPlannedTable>>();
            foreach (var component in components)
            {
                // Without changing their structure, existing tables that refer to each other cannot be filled here.
                if (Compensates && component.Count(d => d.Existing is not null) > 1)
                {
                    foreach (var draft in component)
                    {
                        draft.Blocked = "batch.existing_cycle";
                    }

                    continue;
                }

                var shapes = component.ToDictionary(d => d.Key, d => (Draft: d, Shape: Shape(d) with { ForeignKeys = [.. needs[d].Where(component.Contains).Select(p => Edge(p))] }), StringComparer.OrdinalIgnoreCase);
                var ordered = SchemaOrder.Order(shapes.Values.Select(v => v.Shape).ToList()).Select(o => shapes[SchemaOrder.Key(o.Table.Schema, o.Table.Name)].Draft).ToList();
                if (_targetDialect == "duckdb")
                {
                    DropClosing(ordered);
                }

                units.Add([.. ordered.Select(d => Planned(d, [.. needs[d].Select(p => p.Key)]))]);
            }

            return units;

            static SchemaForeignKey Edge(Draft parent) => new(null, [], parent.Schema, parent.Name, [], "NO ACTION", "NO ACTION");
        }

        // DuckDB checks a foreign key at each insert and cannot add one later: neither a cycle nor a self reference can be kept.
        private void DropClosing(List<Draft> ordered)
        {
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var inUnit = ordered.Select(d => d.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var draft in ordered)
            {
                foreach (var key in draft.ForeignKeys.ToList())
                {
                    var parent = SchemaOrder.Key(key.ReferencedSchema, key.ReferencedTable);
                    if (parent.Equals(draft.Key, StringComparison.OrdinalIgnoreCase) || (inUnit.Contains(parent) && !done.Contains(parent)))
                    {
                        draft.ForeignKeys.Remove(key);
                        Add(draft, "fk.no_equivalent", SolutionState.NoEquivalent, key.Name ?? string.Join(", ", key.Columns),
                            "DuckDB cannot keep a foreign key that closes a cycle; it is not recreated.",
                            $"({string.Join(", ", key.Columns)}) REFERENCES {parent} ({string.Join(", ", key.ReferencedColumns)})");
                    }
                }

                done.Add(draft.Key);
            }
        }

        private static SchemaTable Shape(Draft draft) => draft.Existing
            ?? new SchemaTable(draft.Schema, draft.Name, draft.Columns, draft.PrimaryKey, draft.Uniques, draft.ForeignKeys, [], draft.NativeChecks);

        private BatchPlannedTable Planned(Draft draft, IReadOnlyList<string> dependsOn)
        {
            var target = Shape(draft);
            var columns = draft.Columns.Select(c => c.Name).ToList();
            if (draft.Existing is not null || draft.Blocked is not null || draft.Action != BatchTableAction.Create)
            {
                return new BatchPlannedTable(draft.Source, target, draft.Action, columns, null, [], [], dependsOn, draft.IncludedBy, draft.Blocked);
            }

            // SQLite and DuckDB only take foreign keys inside CREATE TABLE; the others get them after the rows.
            var deferred = Inline ? [] : draft.ForeignKeys.ToHashSet();
            var create = new CreateTableChange(target, deferred)
            {
                TranslatedChecks = draft.Checks,
                CaseSensitiveColumns = [.. draft.CaseSensitive],
            };
            return new BatchPlannedTable(
                draft.Source,
                target with { Indexes = [.. draft.Indexes.Select(i => i.Index)] },
                draft.Action,
                columns,
                create,
                [.. draft.Indexes.Select(i => new CreateIndexChange(target, i.Index)
                {
                    SkipNulls = i.SkipNulls,
                    NullsNotDistinct = i.NullsNotDistinct,
                    PrefixColumns = draft.PrefixIndexes.Contains(i.Index.Name)
                        ? [.. i.Index.Columns.Where(c => IsText(draft, c))]
                        : [],
                })],
                [.. draft.ForeignKeys.Where(deferred.Contains).Select(f => new AddForeignKeyChange(target, f) { SkipExisting = draft.SkipExisting.Contains(f) })],
                dependsOn,
                draft.IncludedBy,
                null);
        }
    }
}
