using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>
/// Plans a batch transfer (ADR-MDA-073) for a target with transactional DDL: which tables go (referenced ones are added), where,
/// in which units and order, and what becomes of each key, index, check and type the target cannot express. It never decides to
/// change a row; what the rows would break is asked to the probe.
/// </summary>
internal sealed partial class BatchTransferPlanner(ISqlCheckTranslator checks) : IBatchTransferPlanner
{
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

    private sealed partial class Run(BatchPlanInput input, Func<SchemaProbe, CancellationToken, Task<long?>> probe, ISqlCheckTranslator checks, CancellationToken cancellationToken)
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
    }
}
