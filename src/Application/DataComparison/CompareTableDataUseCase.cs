using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataComparison;

/// <summary>
/// Compares the rows of two tables (RF-MDA-045, ADR-MDA-076) by hashes, in passes: the source, then the target, then the source
/// again to recover the keys of what was left. The reads are one after the other, so one session serves two tables of one
/// database. Nothing is written, logged or kept besides keys and hashes of the rows that differ.
/// </summary>
internal sealed class CompareTableDataUseCase(
    ISessionManager sessions,
    IRowComparer comparer,
    IStatementClassifier classifier,
    QueryExecutionLimits limits) : ICompareTableDataUseCase
{
    private const int ProgressEveryRows = 2_000;
    private const int DisplayedBytes = 32;

    private enum Pass
    {
        Source,
        Target,
        Keys,
    }

    public async Task<Result<DataCompareColumnsDto>> DescribeAsync(DataCompareRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await GuardedAsync(request, cancellationToken, async token =>
        {
            var resolved = await ComparisonSides.ResolveAsync(sessions, comparer, request, new HashSet<string>(), token, listKeys: true);
            return resolved.IsFailure
                ? (resolved.IsCancelled ? Result<DataCompareColumnsDto>.Cancelled() : resolved.Error!)
                : resolved.Value.Description;
        });
    }

    public async Task<Result<DataComparisonDto>> CompareAsync(
        DataCompareRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await GuardedAsync(request, cancellationToken, async token =>
        {
            // A value that only shows up while reading (a type the driver does not read) takes its column out, and the
            // comparison starts again: it is never counted as equal.
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                var resolved = await ComparisonSides.ResolveAsync(sessions, comparer, request, excluded, token);
                if (resolved.IsFailure)
                {
                    return resolved.IsCancelled ? Result<DataComparisonDto>.Cancelled() : resolved.Error!;
                }

                if (resolved.Value.Sides is not { } sides)
                {
                    return Error.Validation(ComparisonSides.NoKey, resolved.Value.Description.Problem!);
                }

                var (result, badColumn) = await RunAsync(sides, request, progress, token);
                if (badColumn is null)
                {
                    return result;
                }

                if (sides.Compared.First(c => c.Source == badColumn).IsKey)
                {
                    return Error.Validation("compare.key_not_comparable", "A key column has values that cannot be compared.");
                }

                excluded.Add(badColumn);
            }
        });
    }

    public async Task<Result<IReadOnlyList<DifferenceRowDto>>> ReadRowsAsync(
        DataComparisonDto comparison, IReadOnlyList<DataDifference> differences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(differences);
        var request = comparison.Request;
        return await GuardedAsync(request, cancellationToken, async token =>
        {
            var excluded = comparison.Columns.Where(c => !c.IsComparable).Select(c => c.Source).ToHashSet(StringComparer.Ordinal);
            var resolved = await ComparisonSides.ResolveAsync(sessions, comparer, request, excluded, token);
            if (resolved.IsFailure)
            {
                return resolved.IsCancelled ? Result<IReadOnlyList<DifferenceRowDto>>.Cancelled() : resolved.Error!;
            }

            if (resolved.Value.Sides is not { } sides)
            {
                return Error.Validation(ComparisonSides.NoKey, resolved.Value.Description.Problem!);
            }

            var rows = comparer.Create(sides.Rules, sides.Source.Connector, sides.Target.Connector, request.Options ?? new DataCompareOptions(), 0);
            var read = new Dictionary<UInt128, object?[]>[2];
            foreach (var (side, index, fromSource) in new[] { (sides.Source, 0, true), (sides.Target, 1, false) })
            {
                var keys = differences.Select(d => fromSource ? d.SourceKey : d.TargetKey).Where(k => k is not null).Select(k => k!).ToList();
                var loaded = await ComparisonSides.ReadByKeysAsync(side, sides.KeyIndexes, keys, classifier, limits, token);
                if (loaded.IsFailure)
                {
                    return loaded.IsCancelled ? Result<IReadOnlyList<DifferenceRowDto>>.Cancelled() : loaded.Error!;
                }

                read[index] = [];
                foreach (var row in loaded.Value)
                {
                    if (rows.TryHash(row, fromSource, out var hashes, out _))
                    {
                        read[index][hashes.Key] = row;
                    }
                }
            }

            return Result<IReadOnlyList<DifferenceRowDto>>.Success([.. differences.Select(d =>
            {
                var source = d.SourceKey is null ? null : read[0].GetValueOrDefault(d.KeyHash);
                var target = d.TargetKey is null ? null : read[1].GetValueOrDefault(d.KeyHash);
                return new DifferenceRowDto(
                    d,
                    source is null ? null : [.. source.Select(Display)],
                    target is null ? null : [.. target.Select(Display)],
                    [.. sides.Source.Compared.Select((_, i) => source is not null && target is not null && !rows.AreEqual(i, source[i], target[i]))]);
            })]);
        });
    }

    private static string? Display(object? value) => value switch
    {
        null or DBNull => null,
        byte[] { Length: > DisplayedBytes } bytes => System.Convert.ToHexString(bytes, 0, DisplayedBytes) + "… (" + bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes)",
        _ => TransferValues.Text(value),
    };

    private async Task<Result<T>> GuardedAsync<T>(
        DataCompareRequest request, CancellationToken cancellationToken, Func<CancellationToken, Task<Result<T>>> work)
    {
        if (!sessions.TryGet(new SessionId(request.SourceSessionId), out var source)
            || !sessions.TryGet(new SessionId(request.TargetSessionId), out var target))
        {
            return ApplicationErrors.SessionNotFound;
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
                try
                {
                    return await work(linked.Token);
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    return Result<T>.Cancelled();
                }
            }
        }
    }

    private async Task<(Result<DataComparisonDto> Result, string? BadColumn)> RunAsync(
        Sides sides, DataCompareRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var counts = new long[2];
        foreach (var (side, index) in new[] { (sides.Source, 0), (sides.Target, 1) })
        {
            var counted = await TableCopy.CountAsync(side.Handle, side.ObjectId, classifier, limits, cancellationToken);
            if (counted.IsFailure)
            {
                return (counted.IsCancelled ? Result<DataComparisonDto>.Cancelled() : counted.Error!, null);
            }

            counts[index] = counted.Value;
            if (counts[index] > DataCompareLimits.MaxRows)
            {
                return (Error.Validation("compare.too_large", "A table has more than 5,000,000 rows, the most that is compared."), null);
            }
        }

        var comparison = comparer.Create(
            sides.Rules, sides.Source.Connector, sides.Target.Connector, request.Options ?? new DataCompareOptions(), (int)counts[0]);
        var state = new State(sides, comparison, progress);

        // A snapshot of each database, where it costs the writers nothing, so that the passes see the same rows.
        var snapshots = new List<SessionHandle>();
        var snapshot = true;
        try
        {
            foreach (var handle in new[] { sides.Source.Handle, sides.Target.Handle }.Distinct())
            {
                var taken = handle.Connector.SnapshotIsolationLevel is { } level
                    && handle.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable()
                    && (await handle.Session.BeginTransactionAsync(new TransactionOptions(level, true), cancellationToken)).IsSuccess;
                if (taken)
                {
                    snapshots.Add(handle);
                }

                snapshot &= taken;
            }

            foreach (var (pass, total) in new[] { (Pass.Source, counts[0]), (Pass.Target, counts[1]), (Pass.Keys, counts[0]) })
            {
                if (pass == Pass.Keys && state.Pending.Count == 0 && comparison.OnlyInSource == 0)
                {
                    break;
                }

                var error = await ReadAsync(pass == Pass.Target ? sides.Target : sides.Source, new Sink(state, pass, total), cancellationToken);
                if (state.BadColumn is not null)
                {
                    return (Result<DataComparisonDto>.Cancelled(), state.BadColumn);
                }

                if (error is not null)
                {
                    return (error.Code == Error.Cancelled.Code ? Result<DataComparisonDto>.Cancelled() : error, null);
                }
            }
        }
        finally
        {
            foreach (var handle in snapshots)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }
        }

        var mapping = sides.Columns.Select(c => new TransferColumnMapping(c.Source, c.Target)).ToList();
        return (new DataComparisonDto(
            request with { Mapping = mapping, Options = request.Options ?? new DataCompareOptions() },
            sides.Columns,
            state.Same,
            state.Different,
            comparison.OnlyInSource,
            state.OnlyTarget,
            state.Differences,
            snapshot), null);
    }

    private async Task<Error?> ReadAsync(Side side, Sink sink, CancellationToken cancellationToken)
    {
        // No column is marked as key, so that the server does not sort: the order does not matter to hashes.
        var built = side.Handle.Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(
            side.ObjectId, [.. side.Compared.Select(c => new BrowseColumn(c.Name, false, c.Kind))], [], [], PageSize: 1, AfterKey: null, Offset: 0));
        if (built.IsFailure)
        {
            return built.Error;
        }

        var command = built.Value with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(side.Handle.Context.DialectKey, command.Text) != StatementIntent.Read)
        {
            return new Error("compare.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var streamed = await side.Handle.Connector.StreamingExecutor.StreamAsync(side.Handle.Session, command, sink, cancellationToken);
        if (sink.Failure is { } failure)
        {
            return failure;
        }

        if (streamed.IsFailure)
        {
            return streamed.IsCancelled ? Error.Cancelled : streamed.Error;
        }

        sink.Report();
        return null;
    }

    private sealed class State(Sides sides, IRowComparison comparison, IProgress<OperationProgress>? progress)
    {
        public Sides Sides { get; } = sides;

        public IRowComparison Comparison { get; } = comparison;

        public IProgress<OperationProgress>? Progress { get; } = progress;

        /// <summary>Different rows still without the source key.</summary>
        public Dictionary<UInt128, int> Pending { get; } = [];

        public List<DataDifference> Differences { get; } = [];

        public long Same { get; set; }

        public long Different { get; set; }

        public long OnlyTarget { get; set; }

        public int OnlySourceKept { get; set; }

        public string? BadColumn { get; set; }
    }

    private sealed class Sink(State state, Pass pass, long total) : IRowSink
    {
        private long _read;

        public Error? Failure { get; private set; }

        public void Report() => state.Progress?.Report(new OperationProgress(
            pass switch { Pass.Source => "compare.source", Pass.Target => "compare.target", _ => "compare.keys" }, _read, Math.Max(total, _read), null));

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            if (columns.Count != state.Sides.Source.Compared.Count)
            {
                Failure = new Error("compare.columns_mismatch", "The database returned other columns than asked.", ErrorCategory.Provider);
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                return ValueTask.FromResult(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (++_read % ProgressEveryRows == 0)
            {
                Report();
            }

            if (!state.Comparison.TryHash(row, pass != Pass.Target, out var hashes, out var bad))
            {
                state.BadColumn = state.Sides.Compared[bad].Source;
                Failure = Error.Cancelled;
                return ValueTask.FromResult(false);
            }

            switch (pass)
            {
                case Pass.Source:
                    if (_read > DataCompareLimits.MaxRows)
                    {
                        Failure = Error.Validation("compare.too_large", "A table has more than 5,000,000 rows, the most that is compared.");
                    }
                    else if (!state.Comparison.AddSource(hashes))
                    {
                        Failure = DuplicateKey;
                    }

                    break;
                case Pass.Target:
                    AddTarget(row, hashes);
                    break;
                default:
                    Recover(row, hashes);
                    break;
            }

            return ValueTask.FromResult(Failure is null);
        }

        private static Error DuplicateKey => Error.Validation(
            "compare.duplicate_key", "Two rows have the same key once normalized, so they cannot be told apart.");

        private void AddTarget(object?[] row, RowHashes hashes)
        {
            switch (state.Comparison.AddTarget(hashes, out var sourceValues))
            {
                case RowMatch.Same:
                    state.Same++;
                    break;
                case RowMatch.Different:
                    if (++state.Different <= DataCompareLimits.MaxKept)
                    {
                        state.Pending[hashes.Key] = state.Differences.Count;
                        state.Differences.Add(new DataDifference(
                            DataDifferenceKind.Different, hashes.Key, sourceValues, hashes.Values, null,
                            ComparisonSides.KeyOf(row, state.Sides.KeyIndexes)));
                    }

                    break;
                case RowMatch.OnlyTarget:
                    if (++state.OnlyTarget <= DataCompareLimits.MaxKept)
                    {
                        state.Differences.Add(new DataDifference(
                            DataDifferenceKind.OnlyTarget, hashes.Key, default, hashes.Values, null,
                            ComparisonSides.KeyOf(row, state.Sides.KeyIndexes)));
                    }

                    break;
                default:
                    Failure = DuplicateKey;
                    break;
            }
        }

        private void Recover(object?[] row, RowHashes hashes)
        {
            if (state.Pending.Remove(hashes.Key, out var index))
            {
                state.Differences[index] = state.Differences[index] with { SourceKey = ComparisonSides.KeyOf(row, state.Sides.KeyIndexes) };
            }
            else if (state.OnlySourceKept < DataCompareLimits.MaxKept && state.Comparison.IsOnlyInSource(hashes.Key))
            {
                state.OnlySourceKept++;
                state.Differences.Add(new DataDifference(
                    DataDifferenceKind.OnlySource, hashes.Key, hashes.Values, default, ComparisonSides.KeyOf(row, state.Sides.KeyIndexes), null));
            }
        }
    }
}
