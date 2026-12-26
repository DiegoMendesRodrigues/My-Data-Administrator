using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataComparison;

/// <summary>One side of a comparison: its session, table and the compared columns, in the common order.</summary>
internal sealed record Side(SessionHandle Handle, string ObjectId, IReadOnlyList<BrowseColumnDto> All, IReadOnlyList<BrowseColumnDto> Compared)
{
    public string Connector => Handle.Context.ConnectorId.Value;
}

/// <summary>The two sides and the columns that pair them.</summary>
internal sealed record Sides(Side Source, Side Target, IReadOnlyList<ComparedColumn> Columns, IReadOnlyList<int> KeyIndexes)
{
    public IReadOnlyList<ComparedColumn> Compared => [.. Columns.Where(c => c.IsComparable)];

    public IReadOnlyList<RowColumnRule> Rules => [.. Source.Compared.Select((s, i) => new RowColumnRule(
        s.Kind, Target.Compared[i].Kind, s.DataType, Target.Compared[i].DataType, KeyIndexes.Contains(i)))];
}

/// <summary>What the comparison and the synchronization share: resolving the tables and reading rows by key.</summary>
internal static class ComparisonSides
{
    public const string NoKey = "compare.no_key";

    /// <summary>
    /// Loads both tables and pairs their columns. The key is the row key of the target and must be, through the mapping, the
    /// row key of the source; <paramref name="excluded"/> adds columns found not comparable while reading.
    /// </summary>
    public static async Task<Result<(Sides? Sides, DataCompareColumnsDto Description)>> ResolveAsync(
        ISessionManager sessions,
        IRowComparer comparer,
        DataCompareRequest request,
        IReadOnlySet<string> excluded,
        CancellationToken cancellationToken,
        bool listKeys = false)
    {
        if (string.IsNullOrWhiteSpace(request.SourceObjectId) || string.IsNullOrWhiteSpace(request.TargetObjectId))
        {
            return Error.Validation("compare.request_invalid", "Choose the two tables.");
        }

        if (!sessions.TryGet(new SessionId(request.SourceSessionId), out var source)
            || !sessions.TryGet(new SessionId(request.TargetSessionId), out var target))
        {
            return ApplicationErrors.SessionNotFound;
        }

        foreach (var handle in new[] { source, target })
        {
            if (!handle.Capabilities.GetState(CapabilityKeys.DataBrowse).IsUsable())
            {
                return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataBrowse);
            }
        }

        if (TableCopy.SameDatabase(source.Context, target.Context) && request.SourceObjectId == request.TargetObjectId)
        {
            return Error.Validation("compare.same_table", "The source and the target are the same table.");
        }

        var sourceColumns = await BrowseTableDataUseCase.LoadColumnsAsync(source, request.SourceObjectId, null, cancellationToken);
        if (sourceColumns.IsFailure)
        {
            return sourceColumns.IsCancelled ? Result<(Sides?, DataCompareColumnsDto)>.Cancelled() : sourceColumns.Error!;
        }

        var targetColumns = await BrowseTableDataUseCase.LoadColumnsAsync(target, request.TargetObjectId, null, cancellationToken);
        if (targetColumns.IsFailure)
        {
            return targetColumns.IsCancelled ? Result<(Sides?, DataCompareColumnsDto)>.Cancelled() : targetColumns.Error!;
        }

        var mapping = TableCopy.ResolveMapping(request.Mapping, sourceColumns.Value, targetColumns.Value);
        if (mapping.IsFailure)
        {
            return mapping.Error!;
        }

        var targetKey = targetColumns.Value.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToList();
        var sourceKey = sourceColumns.Value.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var keyed = mapping.Value.Where(m => targetKey.Contains(m.Target.Name, StringComparer.Ordinal)).Select(m => m.Source.Name).ToList();
        var hasKey = targetKey.Count > 0 && keyed.Count == targetKey.Count && sourceKey.SetEquals(keyed);

        // The catalog is only read to list the keys or to check one that is not the row key.
        var asked = request.KeyColumns is { Count: > 0 } wanted && !(hasKey && SameColumns(wanted, targetKey)) ? request.KeyColumns : null;
        var choices = new List<IReadOnlyList<string>>();
        if (hasKey)
        {
            choices.Add(targetKey);
        }

        if (listKeys || asked is not null)
        {
            var sourceKeys = await DeclaredKeysAsync(source, request.SourceObjectId, cancellationToken);
            sourceKeys.Add([.. sourceKey]);
            foreach (var key in await DeclaredKeysAsync(target, request.TargetObjectId, cancellationToken))
            {
                var from = mapping.Value.Where(m => key.Contains(m.Target.Name, StringComparer.Ordinal)).Select(m => m.Source.Name).ToList();
                if (from.Count == key.Count && sourceKeys.Any(s => SameColumns(s, from)) && !choices.Any(c => SameColumns(c, key)))
                {
                    choices.Add(key);
                }
            }
        }

        if (asked is not null)
        {
            var chosen = choices.FirstOrDefault(c => SameColumns(c, asked));
            if (chosen is null)
            {
                return Error.Validation("compare.key_invalid", "The chosen columns are not a unique key without NULLs on both tables.");
            }

            targetKey = [.. chosen];
            hasKey = true;
        }
        else if (!hasKey && choices.Count > 0)
        {
            targetKey = [.. choices[0]];
            hasKey = true;
        }

        var columns = mapping.Value.Select(m =>
        {
            var isKey = hasKey && targetKey.Contains(m.Target.Name, StringComparer.Ordinal);
            var comparable = !excluded.Contains(m.Source.Name) && comparer.IsComparable(
                new RowColumnRule(m.Source.Kind, m.Target.Kind, m.Source.DataType, m.Target.DataType, isKey),
                source.Context.ConnectorId.Value, target.Context.ConnectorId.Value);
            return new ComparedColumn(m.Source.Name, m.Target.Name, isKey, comparable, m.Source.DataType, m.Target.DataType);
        }).ToList();

        var problem = !hasKey || columns.Any(c => c.IsKey && !c.IsComparable)
            ? "The two tables need a primary key, or a unique key without NULLs, on columns that correspond."
            : null;
        var description = new DataCompareColumnsDto(
            columns, [.. sourceColumns.Value.Select(c => c.Name)], [.. targetColumns.Value.Select(c => c.Name)], problem)
        {
            KeyChoices = choices,
        };
        if (problem is not null)
        {
            return (default(Sides), description);
        }

        var compared = columns.Where(c => c.IsComparable).ToList();
        var sourceSide = new Side(source, request.SourceObjectId, sourceColumns.Value,
            [.. compared.Select(c => sourceColumns.Value.Single(s => s.Name == c.Source))]);
        var targetSide = new Side(target, request.TargetObjectId, targetColumns.Value,
            [.. compared.Select(c => targetColumns.Value.Single(t => t.Name == c.Target))]);
        var keys = targetKey.Select(k => compared.FindIndex(c => c.Target == k)).ToList();
        return (new Sides(sourceSide, targetSide, columns, keys), description);
    }

    private static bool SameColumns(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b) =>
        a.Count == b.Count && a.ToHashSet(StringComparer.Ordinal).SetEquals(b);

    // Primary and unique constraints whose columns refuse NULL. Unique indexes are left out: a partial one is not a key, and
    // the catalog model does not say which are partial.
    private static async Task<List<IReadOnlyList<string>>> DeclaredKeysAsync(
        SessionHandle handle, string objectId, CancellationToken cancellationToken)
    {
        if (!handle.Capabilities.GetState(CapabilityKeys.SchemaRead).IsUsable()
            || !handle.Lifetime.TryBeginOperation(out var operation))
        {
            return [];
        }

        using (operation)
        {
            var read = await handle.Connector.SchemaReader.ReadAsync(handle.Session, null, cancellationToken);
            if (read.IsFailure)
            {
                return [];
            }

            var parts = objectId.Split('/').Select(Uri.UnescapeDataString).ToArray();
            var schema = parts.Length > 2 ? parts[^2] : null;
            var table = read.Value.Tables.FirstOrDefault(t => t.Name == parts[^1]
                && (t.Schema is null || schema is null || string.Equals(t.Schema, schema, StringComparison.Ordinal)));
            if (table is null)
            {
                return [];
            }

            var required = table.Columns.Where(c => !c.IsNullable).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
            var declared = (table.PrimaryKey is { } primary ? new[] { primary } : []).Concat(table.UniqueKeys);
            return [.. declared.Where(k => k.Columns.Count > 0 && k.Columns.All(required.Contains)).Select(k => k.Columns)];
        }
    }

    /// <summary>Reads the rows of one side that have these keys (as that side returned them), one value per compared column.</summary>
    public static async Task<Result<List<object?[]>>> ReadByKeysAsync(
        Side side,
        IReadOnlyList<int> keyIndexes,
        IReadOnlyList<IReadOnlyList<object?>> keys,
        IStatementClassifier classifier,
        QueryExecutionLimits limits,
        CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>(keys.Count);
        var browser = side.Handle.Connector.DataBrowser;
        var names = side.Compared.Select(c => c.Name).ToList();
        var keyColumns = keyIndexes.Select(i => names[i]).ToList();
        foreach (var chunk in keys.Chunk(browser.MaxKeysPerRead(keyColumns.Count)))
        {
            var built = browser.BuildRowsByKeyCommand(new DataKeyQuery(
                side.ObjectId, names, keyColumns, [.. chunk.Select(k => Bound(side, keyIndexes, k))]));
            if (built.IsFailure)
            {
                return built.Error!;
            }

            var command = built.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds };
            if (classifier.Classify(side.Connector, command.Text) != StatementIntent.Read)
            {
                return new Error("compare.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
            }

            var run = await side.Handle.Connector.QueryExecutor.ExecuteAsync(side.Handle.Session, command, null, cancellationToken);
            if (run.IsFailure)
            {
                return run.IsCancelled ? Result<List<object?[]>>.Cancelled() : run.Error!;
            }

            foreach (var set in run.Value.ResultSets)
            {
                await foreach (var row in set.Rows.WithCancellation(cancellationToken))
                {
                    rows.Add([.. row]);
                }
            }
        }

        return rows;
    }

    /// <summary>
    /// The key as parameters. A CHAR(n) column is read padded, and compared with a text parameter the padding would not match
    /// in every database, so it goes without it.
    /// </summary>
    public static IReadOnlyList<object?> Bound(Side side, IReadOnlyList<int> keyIndexes, IReadOnlyList<object?> key) =>
        [.. key.Select((value, i) => value is string text && IsFixedText(side.Compared[keyIndexes[i]].DataType) ? text.TrimEnd(' ') : value)];

    private static bool IsFixedText(string? type) =>
        type is not null
        && (type.StartsWith("char", StringComparison.OrdinalIgnoreCase) || type.StartsWith("nchar", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("bpchar", StringComparison.OrdinalIgnoreCase))
        && !type.StartsWith("character varying", StringComparison.OrdinalIgnoreCase);

    public static object?[] KeyOf(IReadOnlyList<object?> row, IReadOnlyList<int> keyIndexes) => [.. keyIndexes.Select(i => row[i])];
}
