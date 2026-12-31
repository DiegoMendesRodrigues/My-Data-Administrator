using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Engines.Migration;

// Columns, unique rules, indexes and checks of each table.
internal sealed partial class BatchTransferPlanner
{
    private sealed partial class Run
    {
        private bool IsSpatial(string nativeType)
        {
            var name = nativeType.Split('(')[0].Trim().ToLowerInvariant();
            return Spatial.Contains(name) || name.StartsWith("geometry", StringComparison.Ordinal) || name.StartsWith("geography", StringComparison.Ordinal);
        }

        private void Columns(Draft draft)
        {
            var excluded = draft.Choice.ExcludedColumns ?? [];
            foreach (var column in draft.Source.Columns.Where(c => !excluded.Contains(c.Name, StringComparer.Ordinal)))
            {
                var copied = Column(draft, column);
                if (copied is null)
                {
                    draft.Blocked = "batch.column_not_copyable";
                    Add(draft, "column.not_copyable", SolutionState.ColumnNotCopied, column.Name,
                        $"The values of {column.Name} ({column.NativeType}) cannot be read; transfer the table without this column.", column.NativeType);
                }
                else
                {
                    draft.Columns.Add(copied);
                }
            }

            if (draft.Columns.Count == 0)
            {
                draft.Blocked ??= "batch.no_columns";
            }

            if (draft.Existing is { } existing
                && draft.Columns.Any(c => existing.Columns.All(e => !e.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase))))
            {
                draft.Blocked ??= "batch.columns_missing";
            }
        }

        private SchemaColumn? Column(Draft draft, SchemaColumn column)
        {
            if (IsSpatial(column.NativeType))
            {
                return null;
            }

            if (draft.Existing is not null)
            {
                return column;
            }

            var result = column;
            if (column.DefaultValue?.Contains("nextval(", StringComparison.OrdinalIgnoreCase) == true)
            {
                Add(draft, "default.no_equivalent", SolutionState.NoEquivalent, column.Name, "A default taken from a sequence is not recreated.", column.DefaultValue);
                result = result with { DefaultValue = null };
            }

            if (SameDialect)
            {
                return result;
            }

            var portable = column.PortableType;
            var name = column.NativeType.Split('(')[0].Trim().ToLowerInvariant();
            var unbounded = portable == AdminColumnType.Decimal && (column.Precision is null || column.Precision > 38);
            if (portable is null && !(CompleteAsText.Contains(name) || _sourceDialect == "sqlite"))
            {
                return null;
            }

            if (portable is null || unbounded)
            {
                Add(draft, "type.as_text", SolutionState.Adapted, column.Name, $"The type {column.NativeType} becomes text with the same value.", column.NativeType);
                return result with { PortableType = AdminColumnType.Text, Length = null, Precision = null, Scale = null };
            }

            if (portable == AdminColumnType.Text && column.Length is > 4_000 && SqlServer)
            {
                return result with { Length = null };
            }

            return result;
        }

        private string? Warning(Draft draft, string code, string name) =>
            input.Source.Warnings.FirstOrDefault(w => w.Code == code && w.Target == $"{SchemaOrder.Key(draft.Source.Schema, draft.Source.Name)}{name}")?.Message;

        private bool Has(Draft draft, IReadOnlyList<string> columns) =>
            columns.All(c => draft.Columns.Any(x => x.Name.Equals(c, StringComparison.OrdinalIgnoreCase)));

        private bool Nullable(Draft draft, IReadOnlyList<string> columns) =>
            columns.Any(c => draft.Columns.First(x => x.Name.Equals(c, StringComparison.OrdinalIgnoreCase)).IsNullable);

        private bool Referenced(Draft draft, IReadOnlyList<string> columns) => _drafts.Any(d => d.Blocked is null && d.Source.ForeignKeys.Any(f =>
            ReferenceEquals(SourceTable(f.ReferencedSchema, f.ReferencedTable), draft.Source) && SameSet(f.ReferencedColumns, columns)));

        private void LeftOut(Draft draft, string code, string name, string definition) =>
            Add(draft, code, SolutionState.NoEquivalent, name, $"{name} uses a column that is not transferred; it is not recreated.", definition);

        private void Structure(Draft draft)
        {
            var source = draft.Source;
            foreach (var column in draft.Columns)
            {
                if (Warning(draft, "schema.computed_column", "." + column.Name) is not null)
                {
                    Add(draft, "column.computed", SolutionState.Adapted, column.Name, "A computed column becomes an ordinary column with its current values.");
                }

                if (Warning(draft, "schema.column_extra", "." + column.Name) is not null)
                {
                    Add(draft, "column.extra", SolutionState.Adapted, column.Name, "Comment, collation or generation of the column are not recreated.");
                }
            }

            if (source.PrimaryKey is { } primary)
            {
                if (Has(draft, primary.Columns))
                {
                    draft.PrimaryKey = primary with { Name = Unique(draft, SameDialect ? primary.Name : null, "primary key") };
                }
                else
                {
                    LeftOut(draft, "key.no_equivalent", "PRIMARY KEY", string.Join(", ", primary.Columns));
                }
            }

            var keys = new List<IReadOnlyList<string>>();
            if (draft.PrimaryKey is not null)
            {
                keys.Add(draft.PrimaryKey.Columns);
            }

            foreach (var unique in source.UniqueKeys)
            {
                var label = unique.Name ?? $"UNIQUE ({string.Join(", ", unique.Columns)})";
                if (!Has(draft, unique.Columns))
                {
                    LeftOut(draft, "key.no_equivalent", label, string.Join(", ", unique.Columns));
                    continue;
                }

                keys.Add(unique.Columns);
                UniqueRule(draft, label, unique.Columns, unique.Name, constraint: true);
            }

            foreach (var index in source.Indexes)
            {
                var definition = $"{index.Name} ({string.Join(", ", index.Columns)})";
                if (Warning(draft, "schema.partial_index", "." + index.Name) is not null)
                {
                    Add(draft, "index.no_equivalent", SolutionState.NoEquivalent, index.Name, "A partial or filtered index is not recreated.", definition);
                    continue;
                }

                if (!Has(draft, index.Columns))
                {
                    LeftOut(draft, "index.no_equivalent", index.Name, definition);
                    continue;
                }

                // The key already creates it.
                if (keys.Any(k => k.SequenceEqual(index.Columns, StringComparer.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (index.IsUnique)
                {
                    UniqueRule(draft, index.Name, index.Columns, index.Name, constraint: false);
                }
                else
                {
                    draft.Indexes.Add((index with { Name = IndexName(draft, index.Name) }, false, false));
                }
            }

            foreach (var warning in input.Source.Warnings.Where(w => w.Code == "schema.index_expression"
                         && w.Target?.StartsWith(SchemaOrder.Key(source.Schema, source.Name) + ".", StringComparison.Ordinal) == true))
            {
                Add(draft, "index.no_equivalent", SolutionState.NoEquivalent, warning.Target!, "An index on an expression is not recreated.");
            }

            Checks(draft);
        }

        private string IndexName(Draft draft, string name)
        {
            var prefixed = SameDialect || name.StartsWith(draft.Name + "_", StringComparison.OrdinalIgnoreCase) ? name : $"{draft.Name}_{name}";
            var free = Shorten(prefixed, MaxName);
            for (var i = 2; !_names.Add(free); i++)
            {
                free = Shorten($"{prefixed}_{i}", MaxName);
            }

            if (free != name)
            {
                Add(draft, "name.changed", SolutionState.Adapted, name, $"The index {name} is created as {free}.");
            }

            return free;
        }

        // A unique constraint or index: how NULLs count is not the same everywhere.
        private void UniqueRule(Draft draft, string label, IReadOnlyList<string> columns, string? name, bool constraint)
        {
            var nullable = Nullable(draft, columns);
            var skipNulls = false;
            var notDistinct = false;
            if (nullable && !SameDialect && SqlServer && _sourceDialect != "sqlserver")
            {
                if (Referenced(draft, columns))
                {
                    Add(draft, "unique.no_equivalent", SolutionState.NoEquivalent, label,
                        "SQL Server takes only one NULL, and a filtered index cannot be referenced by a foreign key; the rule is not recreated.", string.Join(", ", columns));
                    return;
                }

                skipNulls = true;
                Add(draft, "unique.filtered", SolutionState.Adapted, label, "Recreated as a filtered unique index: rows with NULL stay free, as in the source.");
            }
            else if (nullable && !SameDialect && _sourceDialect == "sqlserver")
            {
                notDistinct = _targetDialect == "postgresql" && Major(input.Target.ServerVersion) >= 15;
                Add(draft, notDistinct ? "unique.nulls_not_distinct" : "unique.weaker_nulls", SolutionState.Adapted, label,
                    notDistinct ? "Recreated with NULLS NOT DISTINCT: one NULL, as in the source." : "The target accepts several NULLs: the rule is weaker.");
            }

            if (constraint && !skipNulls && !notDistinct)
            {
                draft.Uniques.Add(new SchemaKey(Unique(draft, SameDialect ? name : null, "unique constraint"), columns));
            }
            else
            {
                var index = IndexName(draft, name ?? $"{string.Join('_', columns)}_key");
                draft.Indexes.Add((new SchemaIndex(index, columns, true), skipNulls, notDistinct));
            }
        }

        private static int Major(string? version) =>
            int.TryParse(new string((version ?? string.Empty).TakeWhile(char.IsAsciiDigit).ToArray()), System.Globalization.CultureInfo.InvariantCulture, out var major) ? major : 0;

        private void Checks(Draft draft)
        {
            if (Warning(draft, "schema.checks_not_read", string.Empty) is not null)
            {
                Add(draft, "check.no_equivalent", SolutionState.NoEquivalent, draft.Source.Name, "The CHECK constraints of this table could not be read; they are not recreated.");
            }

            var columns = draft.Columns.Select(c => c.Name).ToList();
            var ignoredByServer = _targetDialect == "mysql" && IgnoresChecks(input.Target.ServerVersion);
            foreach (var check in draft.Source.Checks)
            {
                var label = check.Name ?? "CHECK";
                if (ignoredByServer)
                {
                    Add(draft, "check.no_equivalent", SolutionState.NoEquivalent, label, "This server accepts a check and ignores it.", check.Expression);
                    continue;
                }

                if (SameDialect && draft.Columns.Count == draft.Source.Columns.Count)
                {
                    draft.NativeChecks.Add(check with { Name = Unique(draft, check.Name, "check") });
                }
                else if (!SameDialect && checks.Translate(_sourceDialect, _targetDialect, check.Expression, columns) is { } translated)
                {
                    draft.Checks.Add(translated);
                    Add(draft, "check.translated", SolutionState.Adapted, label, $"The check is written as ({translated}).", check.Expression);
                }
                else
                {
                    Add(draft, "check.no_equivalent", SolutionState.NoEquivalent, label, "The check is not recreated.", check.Expression);
                }
            }
        }

        // MySQL takes CHECK since 8.0.16 only.
        private static bool IgnoresChecks(string? version) =>
            Version.TryParse(new string((version ?? string.Empty).TakeWhile(c => char.IsAsciiDigit(c) || c == '.').ToArray()), out var parsed)
            && parsed < new Version(8, 0, 16);

        // An existing table keeps its structure; only say what it does not have.
        private void CompareExisting(Draft draft)
        {
            var existing = draft.Existing!;
            var wanted = draft.Source.UniqueKeys.Select(u => u.Columns).Concat(draft.Source.Indexes.Select(i => i.Columns));
            if (draft.Source.PrimaryKey is { } primary)
            {
                wanted = wanted.Prepend(primary.Columns);
            }

            foreach (var columns in wanted)
            {
                if (!HasKey(existing, columns) && !existing.Indexes.Any(i => SameSet(i.Columns, columns)))
                {
                    Add(draft, "existing.differs", SolutionState.NoEquivalent, string.Join(", ", columns),
                        "The existing table has no key or index on these columns; its structure is not changed.");
                }
            }

            foreach (var key in draft.Source.ForeignKeys.Where(k => !existing.ForeignKeys.Any(e => SameSet(e.Columns, k.Columns))))
            {
                Add(draft, "existing.differs", SolutionState.NoEquivalent, string.Join(", ", key.Columns), "The existing table has no foreign key on these columns; its structure is not changed.");
            }
        }

        private bool IsText(Draft draft, string column) =>
            draft.Columns.First(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase)).PortableType == AdminColumnType.Text;

        private bool CaseSensitiveSource => _sourceDialect is "postgresql" or "sqlite" or "duckdb" or "oracle" or "firebird";

        private IEnumerable<(Draft Draft, IReadOnlyList<string> Columns, bool Primary)> UniqueSets() => _drafts
            .Where(d => d.Blocked is null && d.Action == BatchTableAction.Create)
            .SelectMany(d => (d.PrimaryKey is { } p ? new[] { (d, p.Columns, true) } : [])
                .Concat(d.Uniques.Select(u => (d, u.Columns, false)))
                .Concat(d.Indexes.Where(i => i.Index.IsUnique).Select(i => (d, i.Index.Columns, false))));
    }
}
