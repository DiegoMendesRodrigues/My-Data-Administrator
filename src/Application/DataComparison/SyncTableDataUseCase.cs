using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.DataComparison;

/// <summary>
/// Takes the differences of a comparison to the target table (ADR-MDA-076), in one direction: delete, update, then insert, in one
/// transaction. It always asks first, with the number of rows of each; the token is tied to the tables, the options and every
/// key and hash. Each row is read again and checked against what was compared, and each command must affect exactly one row,
/// otherwise everything is undone. The audit trail keeps counts and the hash, never keys or values.
/// </summary>
internal sealed class SyncTableDataUseCase(
    ISessionManager sessions,
    IRowComparer comparer,
    IStatementClassifier classifier,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits) : ISyncTableDataUseCase
{
    private const string Operation = "data.sync";
    private const string ConflictCode = "compare.conflict";
    private const int Chunk = 500;
    private const int ProgressEveryRows = 500;

    public async Task<Result<SyncDataResultDto>> ExecuteAsync(
        SyncDataRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var comparison = request.Comparison;
        var deletes = Select(comparison, request.Delete, DataDifferenceKind.OnlyTarget);
        var updates = Select(comparison, request.Update, DataDifferenceKind.Different);
        var inserts = Select(comparison, request.Insert, DataDifferenceKind.OnlySource);
        var total = (request.Delete ? comparison.OnlyTarget : 0) + (request.Update ? comparison.Different : 0)
            + (request.Insert ? comparison.OnlySource : 0);
        if (total == 0)
        {
            return Error.Validation("compare.nothing_to_sync", "There is nothing to change with these options.");
        }

        if (total > DataCompareLimits.MaxChanges)
        {
            return Error.Validation("compare.sync_too_large", "More than 100,000 changes: transfer the table instead.");
        }

        if (deletes.Count + updates.Count + inserts.Count != total
            || deletes.Concat(updates).Any(d => d.TargetKey is null) || inserts.Concat(updates).Any(d => d.SourceKey is null))
        {
            return Error.Validation("compare.request_invalid", "Compare the tables again.");
        }

        if (!sessions.TryGet(new SessionId(comparison.Request.SourceSessionId), out var source)
            || !sessions.TryGet(new SessionId(comparison.Request.TargetSessionId), out var target))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!target.Capabilities.GetState(CapabilityKeys.DataEdit).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataEdit);
        }

        // Everything or nothing: without a transaction the target could be left half synchronized.
        if (!target.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.Transactions);
        }

        var targetName = NameOf(comparison.Request.TargetObjectId);
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write,
            new SqlRiskFacts(deletes.Count > 0 ? StatementRisk.Destructive : StatementRisk.None, targetName),
            target.Context.Environment,
            target.Context.ReadOnly));
        var hash = HashOf(comparison, deletes, updates, inserts);
        if (assessment.Decision == RiskDecision.Block || target.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, hash, (int)total,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        SyncDataResultDto Answer(SyncDataStatus status, string? message = null, IReadOnlyList<string>? keys = null, ConfirmationRequestDto? prompt = null) =>
            new(status, inserts.Count, updates.Count, deletes.Count, keys ?? [], message, prompt);

        if (target.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (!source.Lifetime.TryBeginOperation(out var sourceOperation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (sourceOperation)
        {
            if (!target.Lifetime.TryBeginOperation(out var targetOperation))
            {
                return ApplicationErrors.SessionNotFound;
            }

            using (targetOperation)
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, source.Lifetime.Closing, target.Lifetime.Closing);
                if (request.ConfirmationToken is null
                    || !confirmationTokens.TryConsume(request.ConfirmationToken, comparison.Request.TargetSessionId, hash))
                {
                    var referencing = await ReferencingKeysAsync(target, comparison.Request.TargetObjectId, linked.Token);
                    var ticket = confirmationTokens.Issue(comparison.Request.TargetSessionId, hash);
                    return Answer(SyncDataStatus.ConfirmationRequired, keys: referencing, prompt: new ConfirmationRequestDto(
                        ticket.Token, assessment.Target, StatementIntent.Write.ToString(), deletes.Count > 0,
                        target.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc));
                }

                Result<SyncDataResultDto> outcome;
                try
                {
                    var excluded = comparison.Columns.Where(c => !c.IsComparable).Select(c => c.Source).ToHashSet(StringComparer.Ordinal);
                    var resolved = await ComparisonSides.ResolveAsync(sessions, comparer, comparison.Request, excluded, linked.Token);
                    if (resolved.IsFailure)
                    {
                        outcome = resolved.IsCancelled ? Result<SyncDataResultDto>.Cancelled() : resolved.Error!;
                    }
                    else if (resolved.Value.Sides is not { } sides || !sides.Columns.SequenceEqual(comparison.Columns))
                    {
                        outcome = Answer(SyncDataStatus.Conflict, "The columns of the tables changed. Compare them again.");
                    }
                    else
                    {
                        outcome = await ApplyAsync(sides, comparison, deletes, updates, inserts, Answer, progress, linked.Token);
                    }
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    outcome = Result<SyncDataResultDto>.Cancelled();
                }

                var (auditOutcome, errorCode) = outcome.IsFailure
                    ? (outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Error?.Code)
                    : outcome.Value.Status == SyncDataStatus.Applied
                        ? (AuditOutcome.Succeeded, null)
                        : (AuditOutcome.Failed, outcome.Value.Status switch
                        {
                            SyncDataStatus.Conflict => ConflictCode,
                            SyncDataStatus.CommitUnknown => SessionTransactions.CommitUnknown,
                            _ => "compare.sync_failed",
                        });
                await auditRecorder.RecordAsync(new AuditEntry(
                    target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash, (int)total,
                    auditOutcome, errorCode, Operation));
                return outcome;
            }
        }
    }

    private static List<DataDifference> Select(DataComparisonDto comparison, bool wanted, DataDifferenceKind kind) =>
        wanted ? [.. comparison.Differences.Where(d => d.Kind == kind)] : [];

    private static string NameOf(string objectId)
    {
        var parts = objectId.Split('/');
        return parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : objectId;
    }

    /// <summary>Canonical hash of everything the user confirmed: tables, columns, options, operations, keys and hashes.</summary>
    internal static string HashOf(
        DataComparisonDto comparison, params IReadOnlyList<DataDifference>[] operations)
    {
        var text = new StringBuilder();
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        var request = comparison.Request;
        Add(request.SourceSessionId.ToString("N"));
        Add(request.SourceObjectId);
        Add(request.TargetSessionId.ToString("N"));
        Add(request.TargetObjectId);
        Add(request.Options?.ToString());
        foreach (var column in comparison.Columns)
        {
            Add(column.Source);
            Add(column.Target);
            Add(column.IsComparable ? "1" : "0");
            Add(column.IsKey ? "1" : "0");
        }

        foreach (var list in operations)
        {
            Add(list.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var difference in list)
            {
                Add(difference.KeyHash.ToString("x", CultureInfo.InvariantCulture));
                Add(difference.SourceHash.ToString("x", CultureInfo.InvariantCulture));
                Add(difference.TargetHash.ToString("x", CultureInfo.InvariantCulture));
            }
        }

        return TextHash.Sha256(text.ToString());
    }

    // For the confirmation only: deleting or changing a referenced row may cascade. A read failure does not stop the question.
    private static async Task<IReadOnlyList<string>> ReferencingKeysAsync(SessionHandle target, string objectId, CancellationToken cancellationToken)
    {
        var table = await TableOfAsync(target, objectId, cancellationToken);
        return table?.Referencing ?? [];
    }

    private static async Task<(string? Identity, IReadOnlyList<string> Referencing)?> TableOfAsync(
        SessionHandle target, string objectId, CancellationToken cancellationToken)
    {
        if (!target.Capabilities.GetState(CapabilityKeys.SchemaRead).IsUsable() || target.Connector.SchemaReader is not { } reader)
        {
            return null;
        }

        var read = await reader.ReadAsync(target.Session, null, cancellationToken);
        if (read.IsFailure)
        {
            return null;
        }

        var parts = objectId.Split('/').Select(Uri.UnescapeDataString).ToArray();
        var name = parts[^1];
        var schema = parts.Length > 2 ? parts[^2] : null;
        bool SameSchema(string? other) => other is null || schema is null || string.Equals(other, schema, StringComparison.Ordinal);

        var tables = read.Value.Tables;
        var identity = tables.FirstOrDefault(t => t.Name == name && SameSchema(t.Schema))?.Columns.FirstOrDefault(c => c.IsIdentity)?.Name;
        var referencing = tables
            .SelectMany(t => t.ForeignKeys
                .Where(k => k.ReferencedTable == name && SameSchema(k.ReferencedSchema))
                .Select(k => $"{t.Name} ({string.Join(", ", k.Columns)}) ON DELETE {k.OnDelete}"))
            .ToList();
        return (identity, referencing);
    }

    private async Task<Result<SyncDataResultDto>> ApplyAsync(
        Sides sides,
        DataComparisonDto comparison,
        List<DataDifference> deletes,
        List<DataDifference> updates,
        List<DataDifference> inserts,
        Func<SyncDataStatus, string?, IReadOnlyList<string>?, ConfirmationRequestDto?, SyncDataResultDto> answer,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var target = sides.Target;
        var rows = comparer.Create(sides.Rules, sides.Source.Connector, target.Connector, comparison.Request.Options ?? new DataCompareOptions(), 0);
        var names = target.Compared.Select(c => c.Name).ToList();
        var keyNames = sides.KeyIndexes.Select(i => names[i]).ToList();
        var editTarget = new DataEditTarget(target.ObjectId, [.. target.All.Select(c => c.Name)], keyNames);
        var editor = target.Handle.Connector.DataEditor;
        var identity = inserts.Count > 0 ? (await TableOfAsync(target.Handle, target.ObjectId, cancellationToken))?.Identity : null;
        var (before, after) = identity is not null && names.Contains(identity, StringComparer.Ordinal)
            ? editor.BuildIdentityCommands(editTarget, identity)
            : (null, null);

        // Serializable keeps the rows read again from changing before they are written; where there is no such level, the default.
        var session = target.Handle.Session;
        var begun = await session.BeginTransactionAsync(new TransactionOptions("SERIALIZABLE", false), cancellationToken);
        if (begun.IsFailure && !begun.IsCancelled)
        {
            begun = await session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
        }

        if (begun.IsFailure)
        {
            return begun.IsCancelled ? Result<SyncDataResultDto>.Cancelled() : begun.Error!;
        }

        var done = 0;
        var total = deletes.Count + updates.Count + inserts.Count;
        var turnOff = false;
        var finished = false;
        try
        {
            foreach (var (kind, operations) in new[]
            {
                (DataDifferenceKind.OnlyTarget, deletes), (DataDifferenceKind.Different, updates), (DataDifferenceKind.OnlySource, inserts),
            })
            {
                if (kind == DataDifferenceKind.OnlySource && operations.Count > 0 && before is not null)
                {
                    if (await TableCopy.RunAsync(target.Handle, before, limits, cancellationToken) is { } refused)
                    {
                        return Failed(refused);
                    }

                    turnOff = true;
                }

                foreach (var chunk in operations.Chunk(Chunk))
                {
                    var current = new Dictionary<UInt128, object?[]>();
                    var wanted = new Dictionary<UInt128, object?[]>();
                    if (kind != DataDifferenceKind.OnlySource
                        && await ReadAsync(target, sides, rows, chunk.Select(d => d.TargetKey!), false, current, cancellationToken) is { } targetError)
                    {
                        return Stopped(targetError);
                    }

                    if (kind != DataDifferenceKind.OnlyTarget
                        && await ReadAsync(sides.Source, sides, rows, chunk.Select(d => d.SourceKey!), true, wanted, cancellationToken) is { } sourceError)
                    {
                        return Stopped(sourceError);
                    }

                    foreach (var difference in chunk)
                    {
                        object?[]? source = null;
                        if ((kind != DataDifferenceKind.OnlySource && !Unchanged(rows, current, difference.KeyHash, difference.TargetHash, false))
                            || (kind != DataDifferenceKind.OnlyTarget
                                && (!wanted.TryGetValue(difference.KeyHash, out source) || !Unchanged(rows, wanted, difference.KeyHash, difference.SourceHash, true))))
                        {
                            return answer(SyncDataStatus.Conflict, "A row changed after the comparison. Nothing was kept; compare again.", null, null);
                        }

                        Result<DatabaseCommand> command;
                        if (kind == DataDifferenceKind.OnlyTarget)
                        {
                            command = editor.BuildDelete(editTarget, ComparisonSides.Bound(target, sides.KeyIndexes, difference.TargetKey!));
                        }
                        else
                        {
                            var values = new List<EditValue>();
                            for (var i = 0; i < names.Count; i++)
                            {
                                if (kind == DataDifferenceKind.Different && sides.KeyIndexes.Contains(i))
                                {
                                    continue;
                                }

                                var (value, code) = TransferValues.Convert(source![i], target.Compared[i].Kind);
                                if (code is not null)
                                {
                                    return answer(SyncDataStatus.Failed, $"A value does not fit the column {names[i]}. Nothing was kept.", null, null);
                                }

                                values.Add(new EditValue(names[i], rows.ForTarget(i, value)));
                            }

                            command = kind == DataDifferenceKind.Different
                                ? editor.BuildUpdate(editTarget, values, ComparisonSides.Bound(target, sides.KeyIndexes, difference.TargetKey!))
                                : editor.BuildInsert(editTarget, values);
                        }

                        if (command.IsFailure)
                        {
                            return command.Error!;
                        }

                        var run = await target.Handle.Connector.QueryExecutor.ExecuteAsync(
                            session, command.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
                        if (run.IsFailure)
                        {
                            return run.IsCancelled ? Result<SyncDataResultDto>.Cancelled() : Failed(run.Error!);
                        }

                        if (run.Value.RowsAffected != 1)
                        {
                            return answer(SyncDataStatus.Conflict, "A command did not change exactly one row. Nothing was kept; compare again.", null, null);
                        }

                        if (++done % ProgressEveryRows == 0 || done == total)
                        {
                            progress?.Report(new OperationProgress("sync", done, total, null));
                        }
                    }
                }
            }

            if (turnOff && after is not null)
            {
                turnOff = false;
                if (await TableCopy.RunAsync(target.Handle, after, limits, cancellationToken) is { } refused)
                {
                    return Failed(refused);
                }
            }
            else if (before is null && after is not null && await TableCopy.RunAsync(target.Handle, after, limits, cancellationToken) is { } sequence)
            {
                return Failed(sequence);
            }

            if (await SessionTransactions.CommitAsync(session, cancellationToken) is { } error)
            {
                finished = true;
                return error.Code == SessionTransactions.CommitUnknown
                    ? answer(SyncDataStatus.CommitUnknown, error.Message, null, null)
                    : Failed(error);
            }

            finished = true;
            return answer(SyncDataStatus.Applied, null, null, null);
        }
        finally
        {
            if (!finished)
            {
                await SessionTransactions.RollbackQuietlyAsync(session);
            }

            // SET IDENTITY_INSERT belongs to the session and survives a rollback: it is turned off whatever happens.
            if (turnOff && after is not null)
            {
                await TableCopy.RunAsync(target.Handle, after, limits, CancellationToken.None);
            }
        }

        SyncDataResultDto Failed(Error error) => answer(SyncDataStatus.Failed, error.Message, null, null);

        Result<SyncDataResultDto> Stopped(Error error) => error.Code == Error.Cancelled.Code ? Result<SyncDataResultDto>.Cancelled() : Failed(error);
    }

    private static bool Unchanged(IRowComparison rows, Dictionary<UInt128, object?[]> read, UInt128 key, UInt128 values, bool fromSource) =>
        read.TryGetValue(key, out var row) && rows.TryHash(row, fromSource, out var hashes, out _) && hashes.Values == values;

    private async Task<Error?> ReadAsync(
        Side side, Sides sides, IRowComparison rows, IEnumerable<IReadOnlyList<object?>> keys, bool fromSource,
        Dictionary<UInt128, object?[]> into, CancellationToken cancellationToken)
    {
        var loaded = await ComparisonSides.ReadByKeysAsync(side, sides.KeyIndexes, [.. keys], classifier, limits, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Error.Cancelled : loaded.Error;
        }

        foreach (var row in loaded.Value)
        {
            if (rows.TryHash(row, fromSource, out var hashes, out _))
            {
                into[hashes.Key] = row;
            }
        }

        return null;
    }
}
