using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Engines.Migration;

// What a key needs so that the target takes it: collation and length of its text.
internal sealed partial class BatchTransferPlanner
{
    private sealed partial class Run
    {
        // A case-sensitive source may hold values that the usual collation of SQL Server takes as one.
        private async Task CaseRulesAsync()
        {
            // A column of SQL Server may have its own case sensitive collation, which is not read with the structure.
            if (!CaseSensitiveSource && !SameDialect)
            {
                return;
            }

            foreach (var (draft, columns, primary) in UniqueSets().ToList())
            {
                var text = columns.Where(c => IsText(draft, c)).ToList();
                if (text.Count == 0)
                {
                    continue;
                }

                var label = string.Join(", ", columns);
                if (await probe(new SchemaProbe(SchemaProbeKind.DuplicateKeys, draft.Source, columns, TextColumns: text, IgnoreCase: true), cancellationToken).ConfigureAwait(false) == 0)
                {
                    continue;
                }

                var spaces = await probe(new SchemaProbe(SchemaProbeKind.DuplicateKeys, draft.Source, columns, TextColumns: text), cancellationToken).ConfigureAwait(false);
                if (spaces is > 0)
                {
                    Demote(draft, columns, primary, $"{spaces} value(s) differ only in trailing spaces, which the target ignores.");
                    continue;
                }

                foreach (var column in text)
                {
                    draft.CaseSensitive.Add(column);
                }

                Add(draft, "unique.case_sensitive", SolutionState.Adapted, label, "The columns get a case and accent sensitive collation, so the key holds the same values.");
            }

            SameCollationOnBothSides();
        }

        // The two sides of a foreign key need the same collation.
        private void SameCollationOnBothSides()
        {
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.Create))
                {
                    foreach (var key in draft.Source.ForeignKeys.Where(f => Has(draft, f.Columns)))
                    {
                        var source = SourceTable(key.ReferencedSchema, key.ReferencedTable);
                        var parent = _drafts.FirstOrDefault(d => d.Blocked is null && d.Action == BatchTableAction.Create && ReferenceEquals(d.Source, source));
                        if (parent is null || !Has(parent, key.ReferencedColumns))
                        {
                            continue;
                        }

                        for (var i = 0; i < key.Columns.Count; i++)
                        {
                            var child = draft.Columns.First(c => c.Name.Equals(key.Columns[i], StringComparison.OrdinalIgnoreCase)).Name;
                            var referenced = parent.Columns.First(c => c.Name.Equals(key.ReferencedColumns[i], StringComparison.OrdinalIgnoreCase)).Name;
                            if (draft.CaseSensitive.Contains(child) != parent.CaseSensitive.Contains(referenced))
                            {
                                changed |= draft.CaseSensitive.Add(child) | parent.CaseSensitive.Add(referenced);
                            }
                        }
                    }
                }
            }
        }

        // The key goes without uniqueness, as an ordinary index where it fits.
        private void Demote(Draft draft, IReadOnlyList<string> columns, bool primary, string why)
        {
            var label = string.Join(", ", columns);
            Add(draft, primary ? "key.no_equivalent" : "unique.no_equivalent", SolutionState.NoEquivalent, label, why + " The uniqueness is not recreated.", label);
            if (primary)
            {
                draft.PrimaryKey = null;
            }

            draft.Uniques.RemoveAll(u => u.Columns.SequenceEqual(columns));
            draft.Indexes.RemoveAll(i => i.Index.IsUnique && i.Index.Columns.SequenceEqual(columns));
        }

        // Unbounded text cannot be a key: the longest value decides a length that fits, the same on both sides of a key.
        private async Task TextInKeysAsync()
        {
            var lengths = new Dictionary<(Draft, string), int?>();
            var sets = new List<(Draft Draft, IReadOnlyList<string> Columns, int Limit)>();
            foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.Create))
            {
                if (draft.PrimaryKey is { } p)
                {
                    sets.Add((draft, p.Columns, ClusteredLimit));
                }

                sets.AddRange(draft.Uniques.Select(u => (draft, u.Columns, NonClusteredLimit)));
                sets.AddRange(draft.Indexes.Select(i => (draft, i.Index.Columns, NonClusteredLimit)));
                sets.AddRange(draft.Source.ForeignKeys.Where(f => Has(draft, f.Columns)).Select(f => (draft, f.Columns, ClusteredLimit)));
            }

            // The two sides of a foreign key share one type.
            var links = new List<((Draft, string) Child, (Draft, string) Parent)>();
            foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.Create))
            {
                foreach (var key in draft.Source.ForeignKeys.Where(f => Has(draft, f.Columns)))
                {
                    var parent = _drafts.FirstOrDefault(d => d.Blocked is null && d.Action == BatchTableAction.Create && ReferenceEquals(d.Source, SourceTable(key.ReferencedSchema, key.ReferencedTable)));
                    if (parent is not null && Has(parent, key.ReferencedColumns))
                    {
                        links.AddRange(key.Columns.Select((c, i) => ((draft, Name(draft, c)), (parent, Name(parent, key.ReferencedColumns[i])))));
                    }
                }
            }

            static string Name(Draft d, string column) => d.Columns.First(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase)).Name;

            bool Unsized(Draft d, string column) => d.Columns.First(c => c.Name == column) is { PortableType: AdminColumnType.Text } c && (c.Length is null || c.Length > ClusteredLimit);

            foreach (var (draft, columns, _) in sets)
            {
                foreach (var column in columns.Select(c => Name(draft, c)).Where(c => Unsized(draft, c) && !lengths.ContainsKey((draft, c))))
                {
                    var measured = await probe(new SchemaProbe(SchemaProbeKind.MaxTextLength, draft.Source, [column]), cancellationToken).ConfigureAwait(false);
                    lengths[(draft, column)] = measured is null ? null : (int)Math.Min(measured.Value, int.MaxValue);
                }
            }

            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var (child, parent) in links)
                {
                    foreach (var (from, to) in new[] { (child, parent), (parent, child) })
                    {
                        if (lengths.TryGetValue(from, out var length) && Unsized(to.Item1, to.Item2)
                            && (!lengths.TryGetValue(to, out var other) || (other is not null && (length is null || length > other))))
                        {
                            lengths[to] = length;
                            changed = true;
                        }
                    }
                }
            }

            foreach (var ((draft, column), measured) in lengths)
            {
                var limit = sets.Where(s => s.Draft == draft && s.Columns.Contains(column, StringComparer.OrdinalIgnoreCase)).Select(s => s.Limit)
                    .DefaultIfEmpty(ClusteredLimit).Min();
                if (measured is null || measured > limit)
                {
                    continue;
                }

                var size = TextSizes.Append(ClusteredLimit).Append(NonClusteredLimit).Order().First(s => s >= measured || s >= limit);
                var index = draft.Columns.FindIndex(c => c.Name == column);
                draft.Columns[index] = draft.Columns[index] with { Length = size };
                Add(draft, "type.text_sized", SolutionState.Adapted, column,
                    $"{column} becomes text of up to {size} characters, so it can be a key or be indexed; longer values will be refused later.", number: size);
            }

            // What still does not fit goes without the key or index.
            foreach (var (draft, columns, limit) in sets)
            {
                var sizes = columns.Select(c => draft.Columns.First(x => x.Name.Equals(c, StringComparison.OrdinalIgnoreCase)))
                    .Where(c => c.PortableType == AdminColumnType.Text).Select(c => c.Length).ToList();
                if (sizes.Count == 0 || (sizes.All(s => s is not null) && sizes.Sum(s => s!.Value) <= limit))
                {
                    continue;
                }

                const string Why = "The text is longer than a key of the target accepts, or could not be measured.";
                var primary = draft.PrimaryKey is { } p && p.Columns.SequenceEqual(columns);
                if (primary || draft.Uniques.Any(u => u.Columns.SequenceEqual(columns)) || draft.Indexes.Any(i => i.Index.IsUnique && i.Index.Columns.SequenceEqual(columns)))
                {
                    Demote(draft, columns, primary, Why);
                }
                else if (MySql && draft.Indexes.Any(i => i.Index.Columns.SequenceEqual(columns)))
                {
                    // An ordinary index only needs the start of a long text.
                    foreach (var (index, _, _) in draft.Indexes.Where(i => i.Index.Columns.SequenceEqual(columns)))
                    {
                        draft.PrefixIndexes.Add(index.Name);
                        Add(draft, "index.prefix", SolutionState.Adapted, index.Name, "The index covers the first characters of the long text.");
                    }
                }
                else if (draft.Indexes.RemoveAll(i => i.Index.Columns.SequenceEqual(columns)) > 0)
                {
                    Add(draft, "index.no_equivalent", SolutionState.NoEquivalent, string.Join(", ", columns), Why + " The index is not recreated.", string.Join(", ", columns));
                }
            }
        }
    }
}
