using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataGeneration;

/// <summary>A table of the plan, ready to be written.</summary>
internal sealed record PreparedTable(
    GenerationTablePlan Plan,
    SchemaTable Schema,
    string ObjectId,
    IReadOnlyList<string> AllColumns,
    IReadOnlyList<string> Written,
    RowRecipe Recipe);

/// <summary>The plan of a batch and what was read to build it.</summary>
internal sealed record GenerationContext(
    SchemaSnapshot Schema,
    IReadOnlyList<TableRefDto> Refs,
    IReadOnlyDictionary<string, long> Counts,
    GenerationPlan Plan);

/// <summary>
/// What the preview and the writing share (RF-MDA-036, ADR-MDA-077): the structure, the rows of the referenced tables, the plan,
/// the recipe of each table and the keys of the references. Everything it runs is a read.
/// </summary>
internal sealed class GenerationAnalysis(
    IGenerationPlanner planner,
    IStatementClassifier classifier,
    QueryExecutionLimits limits)
{
    public static Result<SessionHandle> Session(ISessionManager sessions, GenerationRequest request)
    {
        if (request.Tables.Count is 0 or > 500 || request.Tables.All(t => !t.Chosen || t.Excluded))
        {
            return Error.Validation("generate.request_invalid", "Choose at least one table.");
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        foreach (var capability in new[] { CapabilityKeys.SchemaRead, CapabilityKeys.DataEdit, CapabilityKeys.DataImport })
        {
            if (!handle.Capabilities.GetState(capability).IsUsable())
            {
                return ApplicationErrors.CapabilityUnsupported(capability);
            }
        }

        return handle;
    }

    public async Task<Result<GenerationContext>> AnalyseAsync(
        SessionHandle handle, GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new OperationProgress("analyze", null, null, null));
        var read = await handle.Connector.SchemaReader.ReadAsync(handle.Session, null, cancellationToken);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<GenerationContext>.Cancelled() : read.Error!;
        }

        var refs = await TableWalk.ListAsync(handle, cancellationToken);
        if (refs.IsFailure)
        {
            return refs.IsCancelled ? Result<GenerationContext>.Cancelled() : refs.Error!;
        }

        var schema = WithReferencedColumns(read.Value);
        var tables = schema.Tables.ToDictionary(t => SchemaOrder.Key(t.Schema, t.Name), StringComparer.Ordinal);
        if (request.Tables.FirstOrDefault(t => !tables.ContainsKey(SchemaOrder.Key(t.Schema, t.Name))) is { } missing)
        {
            return Error.Validation("generate.table_not_found", $"The table {missing.Name} was not found.");
        }

        // The chosen tables and every table they refer to, however far.
        var closure = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(request.Tables.Select(t => SchemaOrder.Key(t.Schema, t.Name)));
        while (queue.TryDequeue(out var key))
        {
            if (tables.TryGetValue(key, out var table) && closure.Add(key))
            {
                foreach (var foreignKey in table.ForeignKeys)
                {
                    queue.Enqueue(SchemaOrder.Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable));
                }
            }
        }

        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        var done = 0;
        foreach (var key in closure.Order(StringComparer.Ordinal))
        {
            var table = tables[key];
            progress?.Report(new OperationProgress(table.Name, ++done, closure.Count, "analyze"));
            var id = TableCopy.IdOf(refs.Value, table.Schema, table.Name, schema.DatabaseName);
            if (id is null)
            {
                continue;
            }

            // A table that cannot be counted cannot be read: the planner says what follows from that.
            var count = await TableCopy.CountAsync(handle, id, classifier, limits, cancellationToken);
            if (count.IsCancelled)
            {
                return Result<GenerationContext>.Cancelled();
            }

            counts[key] = count.IsSuccess ? count.Value : -1;
        }

        var plan = planner.Plan(schema, request.Tables, counts);
        if (plan.TotalRows > GenerationLimits.MaxRows)
        {
            return Error.Validation("generate.too_many_rows", "A batch takes at most 1,000,000 rows.");
        }

        return new GenerationContext(schema, refs.Value, counts, plan);
    }

    // SQLite takes "REFERENCES parent" without columns: the key is the primary one of the parent. Its rowid key may also be a
    // foreign key (one to one), and then the value comes from the parent and not from the database.
    private static SchemaSnapshot WithReferencedColumns(SchemaSnapshot schema) => schema with
    {
        Tables = [.. schema.Tables.Select(table => table with
        {
            Columns = schema.Dialect != "sqlite" ? table.Columns : [.. table.Columns.Select(column =>
                column.IsIdentity && table.ForeignKeys.Any(f => f.Columns.Contains(column.Name, StringComparer.Ordinal))
                    ? column with { IsIdentity = false }
                    : column)],
            ForeignKeys = [.. table.ForeignKeys.Select(key => key.ReferencedColumns.All(c => c.Length > 0)
                ? key
                : key with
                {
                    ReferencedColumns = schema.Tables
                        .FirstOrDefault(t => t.Name == key.ReferencedTable && t.Schema == key.ReferencedSchema)?.PrimaryKey?.Columns ?? key.ReferencedColumns,
                })],
        })],
    };

    public async Task<Result<PreparedTable>> PrepareAsync(
        SessionHandle handle, GenerationContext context, GenerationTablePlan plan, int seed, CancellationToken cancellationToken)
    {
        var table = context.Schema.Tables.First(t => SchemaOrder.Key(t.Schema, t.Name) == plan.Key);
        var id = TableCopy.IdOf(context.Refs, table.Schema, table.Name, context.Schema.DatabaseName);
        if (id is null)
        {
            return Error.Validation("generate.table_not_found", $"The table {plan.Name} could not be located.");
        }

        var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, id, null, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Result<PreparedTable>.Cancelled() : loaded.Error!;
        }

        var dialect = context.Schema.Dialect;
        var written = plan.Columns
            .Where(c => !c.IsIdentity && (c.ReferencedTable is not null || (c.Generator is not null && c.Generator != GeneratorIds.Skip)))
            .ToList();
        if (written.Count == 0)
        {
            return Error.Validation("generate.nothing_to_write", $"The database fills every column of {plan.Name}: choose a generator for one.");
        }

        var names = written.Select(c => c.Name).ToList();
        var existing = Math.Max(0, context.Counts.GetValueOrDefault(plan.Key));

        // One column of each unique key carries the row number; a key made only of foreign keys draws combinations instead.
        var unique = new HashSet<string>(StringComparer.Ordinal);
        var combination = new List<int>();
        IReadOnlyList<string>? combined = null;
        var sets = (table.PrimaryKey is { } primary ? [primary.Columns] : Array.Empty<IReadOnlyList<string>>())
            .Concat(table.UniqueKeys.Select(k => k.Columns))
            .Concat(table.Indexes.Where(i => i.IsUnique).Select(i => i.Columns));
        foreach (var set in sets)
        {
            if (set.Any(c => table.Columns.Any(t => t.Name == c && t.IsIdentity)))
            {
                continue;
            }

            var free = set.FirstOrDefault(c => !table.ForeignKeys.Any(f => f.Columns.Contains(c, StringComparer.Ordinal)));
            if (free is not null)
            {
                unique.Add(free);
                continue;
            }

            var keys = table.ForeignKeys.Select((f, i) => (Key: f, Index: i)).Where(f => f.Key.Columns.Any(c => set.Contains(c, StringComparer.Ordinal))).ToList();
            if (combination.Count == 0 && keys.All(k => SchemaOrder.Key(k.Key.ReferencedSchema, k.Key.ReferencedTable) != plan.Key))
            {
                combination.AddRange(keys.Select(k => k.Index));
                combined = [.. keys.SelectMany(k => k.Key.Columns)];
            }
        }

        var columns = new List<GeneratedColumn>(written.Count);
        foreach (var column in written)
        {
            var source = table.Columns.First(c => c.Name == column.Name);
            var isUnique = unique.Contains(column.Name);
            var first = 1L;
            var numbered = isUnique || column.Generator == GeneratorIds.Sequence;
            if (numbered && existing > 0)
            {
                first = existing + 1;
                var kind = loaded.Value.FirstOrDefault(c => c.Name == column.Name)?.Kind;
                if (kind is BrowseValueKind.Integer or BrowseValueKind.Decimal)
                {
                    var largest = await LargestAsync(handle, id, column.Name, kind.Value, source.IsNullable, cancellationToken);
                    if (largest.IsFailure)
                    {
                        return largest.IsCancelled ? Result<PreparedTable>.Cancelled() : largest.Error!;
                    }

                    first = largest.Value + 1;
                }
            }

            // SQL Server keeps a single NULL in a unique column.
            var nullPercent = isUnique && dialect == "sqlserver" ? 0 : column.NullPercent;
            columns.Add(new GeneratedColumn(source, column.ReferencedTable is null ? column.Generator : null, nullPercent, column.Argument, isUnique, first));
        }

        var references = table.ForeignKeys
            .Select(f => new GeneratedReference(
                [.. f.Columns.Select(c => names.IndexOf(c)).Where(i => i >= 0)],
                SchemaOrder.Key(f.ReferencedSchema, f.ReferencedTable)))
            .ToList();

        IReadOnlySet<string> used = new HashSet<string>(StringComparer.Ordinal);
        var recipe = new RowRecipe(dialect, plan.Key, seed, columns, references, combination, used);
        if (combined is not null && existing > 0)
        {
            var taken = await ReadKeysAsync(handle, id, loaded.Value, combined, [], GenerationLimits.MaxExistingCombinations, cancellationToken);
            if (taken.IsFailure)
            {
                return taken.IsCancelled ? Result<PreparedTable>.Cancelled() : taken.Error!;
            }

            recipe = recipe with
            {
                UsedCombinations = taken.Value
                    .Select(values => string.Join('\u001f', values.Select(Text)))
                    .ToHashSet(StringComparer.Ordinal),
            };
        }

        return new PreparedTable(plan, table, id, [.. loaded.Value.Select(c => c.Name)], names, recipe);
    }

    /// <summary>Up to 10,000 keys of the table a foreign key refers to, in a fixed order, so that a seed repeats the links.</summary>
    public async Task<Result<IReadOnlyList<IReadOnlyList<object?>>>> ReferenceKeysAsync(
        SessionHandle handle, GenerationContext context, SchemaForeignKey foreignKey, CancellationToken cancellationToken)
    {
        var parent = SchemaOrder.Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable);
        var table = context.Schema.Tables.FirstOrDefault(t => SchemaOrder.Key(t.Schema, t.Name) == parent);
        var id = table is null ? null : TableCopy.IdOf(context.Refs, table.Schema, table.Name, context.Schema.DatabaseName);
        if (table is null || id is null)
        {
            return Error.Validation("generate.table_not_found", $"The table {parent} could not be located.");
        }

        var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, id, null, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Result<IReadOnlyList<IReadOnlyList<object?>>>.Cancelled() : loaded.Error!;
        }

        var nullable = foreignKey.ReferencedColumns.Where(c => table.Columns.Any(t => t.Name == c && t.IsNullable)).ToList();
        return await ReadKeysAsync(handle, id, loaded.Value, foreignKey.ReferencedColumns, nullable, GenerationLimits.MaxReferenceKeys, cancellationToken);
    }

    /// <summary>The invariant text of a value, as the generator writes a combination.</summary>
    internal static string Text(object? value) => value switch
    {
        null => string.Empty,
        byte[] bytes => Convert.ToHexString(bytes),
        decimal d => d.ToString("0.############################", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private async Task<Result<IReadOnlyList<IReadOnlyList<object?>>>> ReadKeysAsync(
        SessionHandle handle,
        string objectId,
        IReadOnlyList<BrowseColumnDto> known,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> notNull,
        int most,
        CancellationToken cancellationToken)
    {
        var picked = new List<BrowseColumn>();
        foreach (var name in columns)
        {
            if (known.FirstOrDefault(c => c.Name == name) is not { } column)
            {
                return Error.Validation("generate.column_not_found", $"The column {name} could not be read.");
            }

            picked.Add(new BrowseColumn(column.Name, false, column.Kind));
        }

        var rows = new List<IReadOnlyList<object?>>();
        const int Page = 10_000;
        while (rows.Count < most)
        {
            var page = await PageAsync(handle, new DataPageQuery(
                objectId, picked, [.. columns.Select(c => new BrowseSort(c, false))],
                [.. notNull.Select(c => new BrowseFilter(c, BrowseOperator.IsNotNull, null))], Page, null, rows.Count), cancellationToken);
            if (page.IsFailure)
            {
                return page.IsCancelled ? Result<IReadOnlyList<IReadOnlyList<object?>>>.Cancelled() : page.Error!;
            }

            rows.AddRange(page.Value.Take(Math.Min(Page, most - rows.Count)));
            if (page.Value.Count <= Page)
            {
                break;
            }
        }

        return rows;
    }

    private async Task<Result<long>> LargestAsync(
        SessionHandle handle, string objectId, string column, BrowseValueKind kind, bool nullable, CancellationToken cancellationToken)
    {
        var page = await PageAsync(handle, new DataPageQuery(
            objectId, [new BrowseColumn(column, false, kind)], [new BrowseSort(column, true)],
            nullable ? [new BrowseFilter(column, BrowseOperator.IsNotNull, null)] : [], 1, null, 0), cancellationToken);
        if (page.IsFailure)
        {
            return page.IsCancelled ? Result<long>.Cancelled() : page.Error!;
        }

        if (page.Value.Count == 0 || page.Value[0][0] is not { } value)
        {
            return 0L;
        }

        return decimal.TryParse(Text(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? (long)Math.Clamp(decimal.Truncate(number), 0m, long.MaxValue / 2)
            : 0L;
    }

    // One page of a generated read, never text of the user; the extra row of the builder is kept to tell that there is more.
    private async Task<Result<List<IReadOnlyList<object?>>>> PageAsync(SessionHandle handle, DataPageQuery query, CancellationToken cancellationToken)
    {
        var built = handle.Connector.DataBrowser.BuildPageCommand(query);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var command = built.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds };
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return new Error("generate.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        if (run.IsFailure)
        {
            return run.IsCancelled ? Result<List<IReadOnlyList<object?>>>.Cancelled() : run.Error!;
        }

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var set in run.Value.ResultSets)
        {
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                rows.Add([.. row]);
            }
        }

        return rows;
    }
}
