using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;

namespace MyDataAdministrator.Application.DataTransfer;

// The path of a target whose DDL commits on its own, the second plans and the suggestions after a failure.
internal sealed partial class BatchTransferUseCase
{
    // Whole structure first, the rows in one transaction, then the keys that need the rows. A failure drops what was created.
    private async Task<UnitOutcome> RunCompensatedAsync(
        SessionHandle source,
        SessionHandle target,
        Analysis analysis,
        IReadOnlyList<Item> unit,
        int position,
        int total,
        RiskAssessment assessment,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var before = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, cancellationToken);
        if (before.IsFailure)
        {
            return UnitOutcome.Failed(before.IsCancelled ? Error.Cancelled : before.Error!);
        }

        // Written before anything is created: if the process dies, the next start says which tables to check, also the ones that
        // were already there and may have received rows.
        var record = new TransferUnit(
            Guid.NewGuid(), target.Context.ConnectionId, target.Context.DatabaseOrCatalog,
            [.. unit.Select(i => i.Table.Key)], timeProvider.GetUtcNow());
        var noted = await leftovers.AddAsync(record, cancellationToken);
        if (noted.IsFailure)
        {
            return UnitOutcome.Failed(noted.Error!);
        }

        var created = new List<Item>();
        var committed = new long[unit.Count];
        var rows = 0L;
        var unanswered = false;
        Error? failure = null;
        try
        {
            progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "create"));
            foreach (var item in unit)
            {
                foreach (var statement in item.Creates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    failure = await RunAllAsync(target, [statement], CancellationToken.None);
                    if (failure is not null)
                    {
                        // No answer: the table may exist. It is neither dropped nor forgotten.
                        unanswered = Unanswered(failure);
                        break;
                    }

                    created.Add(item);
                }

                if (failure is not null)
                {
                    break;
                }
            }

            failure ??= await RunAllAsync(
                target, unit.SelectMany(i => i.Indexes).Concat(unit.SelectMany(i => i.ForeignKeys).Where(k => !k.Late).Select(k => k.Statement)), cancellationToken);
            if (failure is null)
            {
                var begun = await target.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
                failure = begun.IsFailure ? begun.IsCancelled ? Error.Cancelled : begun.Error : null;
                if (failure is null)
                {
                    var ended = false;
                    try
                    {
                        var copied = await CopyUnitAsync(source, target, unit, before.Value, position, total, progress, cancellationToken);
                        failure = copied.Failure;
                        if (failure is null)
                        {
                            failure = await SessionTransactions.CommitAsync(target.Session, cancellationToken);
                            ended = true;
                            if (failure is null)
                            {
                                committed = [.. copied.PerTable];
                                rows = copied.Rows;
                            }
                            else
                            {
                                unanswered = failure.Code == SessionTransactions.CommitUnknown;
                            }
                        }
                    }
                    finally
                    {
                        await TableCopy.RollbackAsync(target, !ended);
                    }
                }
            }

            if (failure is null)
            {
                progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "index"));
                failure = await RunAllAsync(target, unit.SelectMany(i => i.ForeignKeys).Where(k => k.Late).Select(k => k.Statement), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            failure = Error.Cancelled;
        }
#pragma warning disable CA1031 // Whatever happened, what was created has to be dealt with.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure = Unexpected(ex);
        }

        if (failure is null)
        {
            await leftovers.RemoveAsync(record.Id, CancellationToken.None);
            return UnitOutcome.Done(rows);
        }

        // The answer of the commit was lost: nothing is repeated or dropped.
        if (failure.Code == SessionTransactions.CommitUnknown)
        {
            return new UnitOutcome(BatchUnitStatus.Unknown, 0, failure);
        }

        progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "undo"));
        var left = (await CompensateAsync(target, analysis, unit, created, committed, assessment)).ToList();

        // Nothing drops a table that was already there, so the rows it was given stay. Said as undone, they would be copied again.
        left.AddRange(unit.Where((item, i) => item.Creates.Count == 0 && committed[i] > 0)
            .Select(item => $"{item.Table.Key} (it keeps the {committed[IndexOf(unit, item)]} rows copied)"));
        if (unanswered)
        {
            return new UnitOutcome(BatchUnitStatus.Unknown, 0, failure);
        }

        if (left.Count > 0)
        {
            var why = $"{failure.Message} Tables left behind, check them: {string.Join(", ", left)}.";
            return new UnitOutcome(BatchUnitStatus.Incomplete, 0, failure with { Message = why });
        }

        await leftovers.RemoveAsync(record.Id, CancellationToken.None);
        return new UnitOutcome(BatchUnitStatus.Failed, 0, failure);
    }

    private static bool Unanswered(Error failure) =>
        ConnectionLoss.Is(failure) || failure.Category == ErrorCategory.Timeout || failure.Code == Error.Cancelled.Code
        || failure.Code.EndsWith(".session_closed", StringComparison.Ordinal);

    /// <summary>
    /// Drops the tables this run created (confirmed CREATE only), after checking that each one is as created and holds no more
    /// rows than were copied. Never CASCADE. Returns the tables that stay. It is not cancellable.
    /// </summary>
    private async Task<IReadOnlyList<string>> CompensateAsync(
        SessionHandle target, Analysis analysis, IReadOnlyList<Item> unit, IReadOnlyList<Item> created, long[] copied, RiskAssessment assessment)
    {
        if (created.Count == 0)
        {
            return [];
        }

        var left = new List<string>();
        var run = new List<string>();
        Error? failure = null;
        try
        {
            var read = await target.Connector.SchemaReader.ReadAsync(target.Session, null, CancellationToken.None);
            var refs = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, CancellationToken.None);
            if (read.IsFailure || refs.IsFailure)
            {
                failure = read.Error ?? refs.Error;
                left.AddRange(created.Select(i => i.Table.Key));
            }
            else
            {
                var drops = new List<(Item Item, SchemaTable Found)>();
                foreach (var item in created)
                {
                    var planned = item.Table.Target;
                    var found = read.Value.Tables.FirstOrDefault(t => t.Name.Equals(planned.Name, StringComparison.OrdinalIgnoreCase)
                        && (planned.Schema is null || string.Equals(t.Schema, planned.Schema, StringComparison.OrdinalIgnoreCase)));
                    if (found is null)
                    {
                        continue;
                    }

                    var same = found.Columns.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(planned.Columns.Select(c => c.Name));
                    var id = TargetId(item.Table, refs.Value, target.Context.DatabaseOrCatalog);
                    var counted = id is null ? null : await TableCopy.CountAsync(target, id, classifier, limits, CancellationToken.None);
                    long? count = counted is { IsSuccess: true } ? counted.Value : null;
                    if (same && count is { } held && held <= copied[IndexOf(unit, item)])
                    {
                        drops.Add((item, found));
                    }
                    else
                    {
                        // Why it is kept: the person has to check it.
                        var why = !same ? "its columns are not the ones created"
                            : count is { } rows ? $"it holds {rows} rows"
                            : $"its rows could not be counted: {counted?.Error?.Message ?? "the table is not listed"}";
                        left.Add($"{item.Table.Key} ({why})");
                    }
                }

                // Keys between the new tables come off first, or neither table of a cycle could be dropped.
                var names = drops.Select(d => d.Found.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var (_, table) in drops)
                {
                    foreach (var key in table.ForeignKeys.Where(f => drops.Count > 1 && names.Contains(f.ReferencedTable) && f.Name is not null))
                    {
                        var script = Render(target, analysis.TargetDialect, [new DropForeignKeyChange(table, key)], []);
                        if (script.IsSuccess && await RunAllAsync(target, script.Value, CancellationToken.None) is null)
                        {
                            run.AddRange(script.Value.Select(s => s.Text));
                        }
                    }
                }

                foreach (var (item, _) in Enumerable.Reverse(drops))
                {
                    if (await RunAllAsync(target, [item.Drop!], CancellationToken.None) is { } refused)
                    {
                        failure = refused;
                        left.Add($"{item.Table.Key} (the drop was refused: {refused.Message})");
                    }
                    else
                    {
                        run.Add(item.Drop!.Text);
                    }
                }
            }
        }
#pragma warning disable CA1031 // The tables that could not be undone are reported.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure = Unexpected(ex);
            left = [.. created.Select(i => i.Table.Key)];
        }

        await auditRecorder.RecordAsync(new AuditEntry(
            target.Context, Guid.NewGuid(), StatementIntent.SchemaChange, assessment, true, TextHash.Sha256(string.Join("\n;\n", run)), run.Count,
            left.Count == 0 ? AuditOutcome.Succeeded : AuditOutcome.Failed, failure?.Code, UndoOperation));
        return left;
    }

    private static int IndexOf(IReadOnlyList<Item> unit, Item item)
    {
        for (var i = 0; i < unit.Count; i++)
        {
            if (ReferenceEquals(unit[i], item))
            {
                return i;
            }
        }

        return 0;
    }

    private async Task<bool> HasOrphansAsync(SessionHandle source, Item item, SchemaForeignKey planned, SchemaSnapshot? model, CancellationToken cancellationToken)
    {
        var original = item.Table.Source.ForeignKeys.FirstOrDefault(f => f.Columns.SequenceEqual(planned.Columns, StringComparer.OrdinalIgnoreCase));
        if (original is null)
        {
            return false;
        }

        var parent = model?.Tables.FirstOrDefault(t => t.Name == original.ReferencedTable && t.Schema == original.ReferencedSchema);
        var probe = new SchemaProbe(
            SchemaProbeKind.OrphanRows, item.Table.Source, original.Columns,
            parent?.Schema ?? original.ReferencedSchema, original.ReferencedTable, original.ReferencedColumns);
        return await ProbeAsync(source, probe, cancellationToken) is > 0;
    }

    // The same unit with the foreign keys whose rows have no parent written for new rows only; null when none has.
    private async Task<IReadOnlyList<Item>?> SecondPlanAsync(SessionHandle source, IReadOnlyList<Item> unit, CancellationToken cancellationToken)
    {
        var changed = false;
        var items = new List<Item>();
        foreach (var item in unit)
        {
            var keys = item.ForeignKeys.ToList();
            foreach (var second in item.Fallbacks)
            {
                var index = keys.FindIndex(k => k.Key == second.Key);
                if (index >= 0 && await HasOrphansAsync(source, item, second.Key, null, cancellationToken))
                {
                    keys[index] = second;
                    changed = true;
                }
            }

            items.Add(item with { ForeignKeys = keys, Fallbacks = [] });
        }

        return changed ? items : null;
    }

    // Which rules the rows of a failed unit break. Only counts are asked, and nothing is changed without a new confirmation.
    private async Task<IReadOnlyList<BatchDroppedRule>> SuggestAsync(SessionHandle source, Analysis analysis, IReadOnlyList<Item> unit, CancellationToken cancellationToken)
    {
        var found = new List<BatchDroppedRule>();
        try
        {
            foreach (var item in unit.Where(i => i.Table.Create is not null))
            {
                var from = item.Table.Source;
                var target = item.Table.Target;
                var sets = (target.PrimaryKey is { } p ? new[] { p.Columns } : [])
                    .Concat(target.UniqueKeys.Select(u => u.Columns))
                    .Concat(target.Indexes.Where(i => i.IsUnique).Select(i => i.Columns));
                foreach (var columns in sets)
                {
                    if (await ProbeAsync(source, new SchemaProbe(SchemaProbeKind.DuplicateKeys, from, columns), cancellationToken) is > 0)
                    {
                        found.Add(new BatchDroppedRule(from.Schema, from.Name, BatchRuleKind.Key, columns));
                    }
                }

                var keys = item.ForeignKeys.Select(k => k.Key).Concat(item.Table.Create!.Table.ForeignKeys.Where(f => !item.Table.Create.DeferredForeignKeys.Contains(f)));
                foreach (var key in keys.Distinct())
                {
                    if (await HasOrphansAsync(source, item, key, analysis.Source, cancellationToken))
                    {
                        found.Add(new BatchDroppedRule(from.Schema, from.Name, BatchRuleKind.ForeignKey, key.Columns));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return [];
        }

        return found;
    }
}
