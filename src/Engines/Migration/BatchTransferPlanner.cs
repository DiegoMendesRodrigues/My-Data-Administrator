using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>
/// Plans a batch transfer (ADR-MDA-073) for a target with transactional DDL: which tables go (referenced ones are added), where,
/// in which units and order, and what becomes of each key, index, check and type the target cannot express. It never decides to
/// change a row; what the rows would break is asked to the probe.
/// </summary>
internal sealed class BatchTransferPlanner(ISqlCheckTranslator checks) : IBatchTransferPlanner
{
    private const int ClusteredLimit = 450;
    private const int NonClusteredLimit = 850;
    private static readonly int[] TextSizes = [50, 100, 200, 255];
    private static readonly string[] Spatial = ["geometry", "geography", "point", "linestring", "polygon", "multipoint", "multilinestring", "multipolygon", "geometrycollection", "hierarchyid"];

    // Types that have no portable equivalent but arrive as complete text.
    private static readonly string[] CompleteAsText =
    [
        "json", "jsonb", "xml", "interval", "inet", "cidr", "macaddr", "macaddr8", "money", "smallmoney", "time", "timetz", "time without time zone",
        "time with time zone", "enum", "set", "year", "hugeint", "uhugeint", "ubigint", "uinteger", "usmallint", "utinyint", "bit varying",
    ];

    public async Task<BatchPlan> PlanAsync(BatchPlanInput input, Func<SchemaProbe, CancellationToken, Task<long?>> probe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(probe);
        var run = new Run(input, probe, checks, cancellationToken);
        return await run.BuildAsync().ConfigureAwait(false);
    }

    private sealed class Draft
    {
        public required SchemaTable Source { get; init; }

        public required BatchTableChoice Choice { get; init; }

        public string? IncludedBy { get; init; }

        public BatchTableAction Action { get; set; }

        public string? Schema { get; set; }

        public string Name { get; set; } = string.Empty;

        public SchemaTable? Existing { get; set; }

        public string? Blocked { get; set; }

        public List<SchemaColumn> Columns { get; set; } = [];

        public SchemaKey? PrimaryKey { get; set; }

        public List<SchemaKey> Uniques { get; } = [];

        public List<SchemaForeignKey> ForeignKeys { get; } = [];

        public HashSet<SchemaForeignKey> SkipExisting { get; } = [];

        public List<(SchemaIndex Index, bool SkipNulls, bool NullsNotDistinct)> Indexes { get; } = [];

        public List<string> Checks { get; } = [];

        public List<SchemaCheck> NativeChecks { get; } = [];

        public HashSet<string> CaseSensitive { get; } = new(StringComparer.Ordinal);

        public HashSet<string> PrefixIndexes { get; } = new(StringComparer.Ordinal);

        public string Key => SchemaOrder.Key(Schema, Name);
    }

    private sealed class Run(BatchPlanInput input, Func<SchemaProbe, CancellationToken, Task<long?>> probe, ISqlCheckTranslator checks, CancellationToken cancellationToken)
    {
        private readonly List<SolutionItem> _items = [];
        private readonly List<Draft> _drafts = [];
        private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _taken = new(StringComparer.OrdinalIgnoreCase);
        private readonly string _sourceDialect = input.Source.Dialect;
        private readonly string _targetDialect = input.Target.Dialect;
        private readonly Dictionary<SchemaTable, SchemaTable> _transferred = new(ReferenceEqualityComparer.Instance);

        private bool SameDialect => _sourceDialect == _targetDialect;

        private bool SqlServer => _targetDialect == "sqlserver";

        private bool Inline => _targetDialect is "sqlite" or "duckdb";

        private bool MySql => _targetDialect is "mysql" or "mariadb";

        // Each DDL statement commits on its own: a failed unit is undone by dropping what it created.
        private bool Compensates => MySql || _targetDialect is "oracle" or "firebird";

        // Only these add a foreign key that holds for new rows and leaves the existing ones.
        private bool CanSkipExisting => _targetDialect is "postgresql" or "sqlserver" or "oracle";

        private int ClusteredLimit => _targetDialect switch { "mysql" or "mariadb" => 768, "oracle" => 1_000, "firebird" => 400, _ => 450 };

        private int NonClusteredLimit => _targetDialect == "sqlserver" ? 850 : ClusteredLimit;

        public async Task<BatchPlan> BuildAsync()
        {
            CollectNames();
            Select();
            foreach (var draft in _drafts)
            {
                Place(draft);
            }

            foreach (var draft in _drafts.Where(d => d.Blocked is null))
            {
                Columns(draft);
            }

            foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.Create))
            {
                Structure(draft);
            }

            foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.UseExisting))
            {
                CompareExisting(draft);
            }

            DropRules();

            // The usual collations of SQL Server and MySQL take as one what other databases keep apart.
            if (SqlServer || MySql)
            {
                await CaseRulesAsync().ConfigureAwait(false);
            }

            if (!SameDialect && (SqlServer || Compensates))
            {
                await TextInKeysAsync().ConfigureAwait(false);
            }

            foreach (var draft in _drafts.Where(d => d.Blocked is null && d.Action == BatchTableAction.Create))
            {
                await ForeignKeysAsync(draft).ConfigureAwait(false);
            }

            if (SqlServer)
            {
                CascadePaths();
            }

            var units = Units();
            var blocked = _drafts.Where(d => d.Blocked is not null).Select(d => Planned(d, [])).ToList();
            return new BatchPlan(units, blocked, _items);
        }

        private void Add(Draft draft, string code, SolutionState state, string name, string message, string? definition = null, long? number = null) =>
            _items.Add(new SolutionItem(draft.Key, code, state, name, message, definition, number));

        // Keys the user gave up after a failure; the foreign keys are handled where they are planned.
        private void DropRules()
        {
            foreach (var rule in input.Request.DroppedRules ?? [])
            {
                if (rule.Kind == BatchRuleKind.Key
                    && _drafts.FirstOrDefault(d => d.Blocked is null && d.Action == BatchTableAction.Create && Matches(rule.Schema, rule.Table, d.Source)) is { } draft)
                {
                    Demote(draft, rule.Columns, draft.PrimaryKey is { } p && SameSet(p.Columns, rule.Columns), "The rows of the source repeat its values.");
                }
            }
        }

        private bool Dropped(Draft draft, SchemaForeignKey key) => (input.Request.DroppedRules ?? []).Any(r =>
            r.Kind == BatchRuleKind.ForeignKey && Matches(r.Schema, r.Table, draft.Source) && SameSet(r.Columns, key.Columns));

        private void CollectNames()
        {
            foreach (var table in input.Target.Tables)
            {
                _taken.Add(SchemaOrder.Key(table.Schema, table.Name));
                foreach (var name in table.UniqueKeys.Select(k => k.Name).Append(table.PrimaryKey?.Name).Concat(table.ForeignKeys.Select(f => f.Name))
                             .Concat(table.Checks.Select(c => c.Name)).Concat(table.Indexes.Select(i => (string?)i.Name)).Append(table.Name))
                {
                    if (name is not null)
                    {
                        _names.Add(name);
                    }
                }
            }
        }

        private static bool Matches(string? schema, string name, SchemaTable table) =>
            string.Equals(table.Name, name, StringComparison.OrdinalIgnoreCase) && (schema is null || string.Equals(table.Schema, schema, StringComparison.OrdinalIgnoreCase));

        private SchemaTable? SourceTable(string? schema, string name) =>
            input.Source.Tables.FirstOrDefault(t => t.Schema == schema && t.Name == name)
            ?? input.Source.Tables.FirstOrDefault(t => Matches(schema, name, t));

        // The tables picked, plus those their foreign keys need and the target does not have.
        private void Select()
        {
            var ignored = new HashSet<SchemaTable>(ReferenceEqualityComparer.Instance);
            foreach (var choice in input.Request.Tables)
            {
                if (SourceTable(choice.Schema, choice.Name) is not { } table)
                {
                    continue;
                }

                if (choice.Action == BatchTableAction.Ignore)
                {
                    ignored.Add(table);
                }
                else if (choice.Action == BatchTableAction.AlreadyTransferred)
                {
                    ignored.Add(table);
                    if (InTarget(TargetSchemaOf(table), choice.TargetName ?? table.Name) is { } done)
                    {
                        _transferred[table] = done;
                    }
                }
                else if (_drafts.All(d => !ReferenceEquals(d.Source, table)))
                {
                    _drafts.Add(new Draft { Source = table, Choice = choice });
                }
            }

            for (var i = 0; i < _drafts.Count; i++)
            {
                var from = _drafts[i];
                foreach (var key in from.Source.ForeignKeys)
                {
                    var parent = SourceTable(key.ReferencedSchema, key.ReferencedTable);
                    if (parent is null || ignored.Contains(parent) || _drafts.Any(d => ReferenceEquals(d.Source, parent)) || ReferencedInTarget(parent, key) is not null)
                    {
                        continue;
                    }

                    _drafts.Add(new Draft { Source = parent, Choice = new BatchTableChoice(parent.Schema, parent.Name), IncludedBy = from.Source.Name });
                }
            }
        }

        private string? TargetSchemaOf(SchemaTable source) => _targetDialect switch
        {
            "sqlite" => "main",
            "mysql" or "mariadb" => null,
            _ => input.Request.TargetSchema
                ?? (SameDialect ? source.Schema : _targetDialect switch { "postgresql" => "public", "sqlserver" => "dbo", "duckdb" => "main", _ => null }),
        };

        private SchemaTable? InTarget(string? schema, string name) =>
            input.Target.Tables.FirstOrDefault(t => Matches(schema, name, t));

        private SchemaTable? ReferencedInTarget(SchemaTable parent, SchemaForeignKey key)
        {
            var table = _transferred.GetValueOrDefault(parent) ?? InTarget(TargetSchemaOf(parent), parent.Name);
            return table is not null && HasKey(table, key.ReferencedColumns) ? table : null;
        }

        private static bool SameSet(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
            a.Count == b.Count && a.All(x => b.Contains(x, StringComparer.OrdinalIgnoreCase));

        private static bool HasKey(SchemaTable table, IReadOnlyList<string> columns) =>
            (table.PrimaryKey is { } primary && SameSet(primary.Columns, columns))
            || table.UniqueKeys.Any(u => SameSet(u.Columns, columns))
            || table.Indexes.Any(i => i.IsUnique && SameSet(i.Columns, columns));

        // Where the table goes: a new one, an empty existing one, or nowhere.
        private void Place(Draft draft)
        {
            draft.Schema = TargetSchemaOf(draft.Source);
            var wanted = string.IsNullOrWhiteSpace(draft.Choice.TargetName) ? draft.Source.Name : draft.Choice.TargetName;
            draft.Name = wanted;
            var existing = InTarget(draft.Schema, wanted);
            var rows = existing is null ? 0 : input.TargetRows.GetValueOrDefault(SchemaOrder.Key(existing.Schema, existing.Name));
            var isSource = input.SameDatabase && existing is not null && Matches(draft.Source.Schema, draft.Source.Name, existing);
            draft.Action = draft.Choice.Action ?? (existing is not null && rows == 0 && !isSource ? BatchTableAction.UseExisting : BatchTableAction.Create);
            if (draft.Action == BatchTableAction.UseExisting)
            {
                draft.Existing = existing;
                if (existing is null || isSource || rows > 0 || _drafts.Any(d => d != draft && ReferenceEquals(d.Existing, existing)))
                {
                    draft.Blocked = existing is null ? "batch.target_missing" : isSource ? "batch.same_table" : "batch.target_not_empty";
                    return;
                }

                draft.Schema = existing.Schema;
                draft.Name = existing.Name;
                return;
            }

            var free = wanted;
            for (var i = 2; _taken.Contains(SchemaOrder.Key(draft.Schema, free)); i++)
            {
                free = Shorten($"{wanted}_{i}", MaxName);
            }

            if (free != wanted)
            {
                draft.Name = free;
                Add(draft, "table.renamed", SolutionState.Adapted, wanted, $"The name {wanted} is taken in the target; the table is created as {free}.");
            }

            _taken.Add(draft.Key);
            _names.Add(free);
        }

        private int MaxName => _targetDialect switch { "postgresql" or "firebird" => 63, "mysql" or "mariadb" => 64, _ => 128 };

        private static string Shorten(string name, int max)
        {
            if (Encoding.UTF8.GetByteCount(name) <= max)
            {
                return name;
            }

            var suffix = "_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
            var head = name;
            while (Encoding.UTF8.GetByteCount(head) > max - suffix.Length)
            {
                head = head[..^1];
            }

            return head.TrimEnd() + suffix;
        }

        // Constraint and index names are unique in the schema in several databases: a taken or long one gets another.
        private string? Unique(Draft draft, string? name, string kind)
        {
            if (name is null || (!SameDialect && name.Equals("PRIMARY", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            var free = Shorten(name, MaxName);
            for (var i = 2; !_names.Add(free); i++)
            {
                free = Shorten($"{name}_{i}", MaxName);
            }

            if (free != name)
            {
                Add(draft, "name.changed", SolutionState.Adapted, name, $"The {kind} {name} is created as {free}: the name is taken or too long in the target.");
            }

            return free;
        }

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
            var components = new List<List<Draft>>();
            void Visit(Draft draft)
            {
                index[draft] = low[draft] = index.Count;
                stack.Push(draft);
                foreach (var next in needs[draft])
                {
                    if (!index.ContainsKey(next))
                    {
                        Visit(next);
                        low[draft] = Math.Min(low[draft], low[next]);
                    }
                    else if (stack.Contains(next))
                    {
                        low[draft] = Math.Min(low[draft], index[next]);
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
