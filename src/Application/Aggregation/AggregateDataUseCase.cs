using MyDataAdministrator.Application.Abstractions.Aggregation;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Aggregation;

/// <summary>
/// Groups and calculates (RF-MDA-037, ADR-MDA-075). Like the export it is a read generated or checked here: it does not go
/// through the editor's execution flow (no history, confirmation or audit), honours the session lifetime and refuses text the
/// classifier does not see as one read. Values are never logged.
/// </summary>
internal sealed class AggregateDataUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IRowAggregatorFactory aggregators,
    QueryExecutionLimits limits) : IAggregateDataUseCase
{
    /// <summary>Rows between two progress reports.</summary>
    public const int ProgressEveryRows = 10_000;

    private static Error Unsupported { get; } =
        Error.Unsupported("aggregate.unsupported", "This connection can only calculate over the loaded rows.");

    private static Error SingleRead { get; } =
        Error.Validation("aggregate.requires_single_read", "Only one read statement can be calculated as a whole.");

    public Task<bool> CanReadAllAsync(Guid sessionId) =>
        Task.FromResult(sessions.TryGet(new SessionId(sessionId), out var handle) && handle.Connector.DataBrowser.SupportsAggregation);

    public Task<Result<AggregateResult>> AggregateRowsAsync(RowsAggregateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = aggregators.Create(request.Columns, request.Spec);
        if (created.IsFailure)
        {
            return Task.FromResult<Result<AggregateResult>>(created.Error!);
        }

        foreach (var row in request.Rows)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(Result<AggregateResult>.Cancelled());
            }

            if (!created.Value.Add(row))
            {
                break;
            }
        }

        return Task.FromResult(created.Value.Complete());
    }

    public Task<Result<AggregateResult>> AggregateTableAsync(TableAggregateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(request.SessionId, CapabilityKeys.DataBrowse, (handle, token) => TableAsync(handle, request, token), cancellationToken);
    }

    public Task<Result<AggregateResult>> AggregateQueryAsync(
        QueryAggregateRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(request.SessionId, CapabilityKeys.DataExport, (handle, token) => QueryAsync(handle, request, progress, token), cancellationToken);
    }

    private async Task<Result<AggregateResult>> RunAsync(
        Guid sessionId,
        string capability,
        Func<SessionHandle, CancellationToken, Task<Result<AggregateResult>>> action,
        CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(capability).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(capability);
        }

        if (!handle.Connector.DataBrowser.SupportsAggregation)
        {
            return Unsupported;
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await action(handle, linked.Token);
            }
            catch (OperationCanceledException)
            {
                return Result<AggregateResult>.Cancelled();
            }
        }
    }

    private async Task<Result<AggregateResult>> TableAsync(SessionHandle handle, TableAggregateRequest request, CancellationToken cancellationToken)
    {
        var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, request.ObjectId, null, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Result<AggregateResult>.Cancelled() : loaded.Error!;
        }

        var converted = BrowseTableDataUseCase.ConvertFilters(loaded.Value, request.Filters);
        if (converted.IsFailure)
        {
            return converted.Error!;
        }

        var kinds = loaded.Value.ToDictionary(c => c.Name, c => c.Kind, StringComparer.Ordinal);
        foreach (var name in request.Spec.GroupBy)
        {
            if (kinds.TryGetValue(name, out var kind) && kind == BrowseValueKind.Binary)
            {
                return Error.Validation("aggregate.column_kind", "Binary columns can only be counted.");
            }
        }

        foreach (var measure in request.Spec.Measures)
        {
            if (kinds.TryGetValue(measure.Column, out var kind) && !Allows(kind, measure.Function))
            {
                return Error.Validation("aggregate.column_kind", "This calculation does not fit the type of the column.");
            }
        }

        var columns = loaded.Value.Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey, c.Kind)).ToArray();
        var built = handle.Connector.DataBrowser.BuildAggregateCommand(
            new DataAggregateQuery(request.ObjectId, columns, converted.Value, request.Spec, AggregateLimits.MaxGroups));
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var sink = new CollectSink(AggregateLimits.MaxGroups + 1);
        var streamed = await StreamAsync(handle, built.Value, sink, generated: true, cancellationToken);
        return streamed ?? aggregators.FromServer(request.Spec, sink.Rows);
    }

    private async Task<Result<AggregateResult>> QueryAsync(
        SessionHandle handle,
        QueryAggregateRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Sql))
        {
            return SingleRead;
        }

        if (request.Sql.Length > limits.MaxSqlLength)
        {
            return ApplicationErrors.SqlTooLong(limits.MaxSqlLength);
        }

        var split = splitter.Split(dialects.Resolve(handle.Context.ConnectorId.Value).Id, request.Sql);
        if (split.Statements.Count != 1 || !split.IsComplete || split.HasBatchRepeat)
        {
            return SingleRead;
        }

        var sink = new AggregateSink(aggregators, request.Spec, progress);
        var command = new DatabaseCommand(request.Sql, new Dictionary<string, object?>(), null, true);
        var streamed = await StreamAsync(handle, command, sink, generated: false, cancellationToken);
        if (streamed is not null)
        {
            return streamed;
        }

        return sink.Failure is { } failure ? failure
            : sink.Aggregator is { } aggregator ? aggregator.Complete()
            : new Error("aggregate.no_result", "The server returned no result set.", ErrorCategory.Provider);
    }

    // Null when the read went well; otherwise the outcome to return.
    private async Task<Result<AggregateResult>?> StreamAsync(
        SessionHandle handle,
        DatabaseCommand command,
        IRowSink sink,
        bool generated,
        CancellationToken cancellationToken)
    {
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return generated
                ? new Error("aggregate.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider)
                : SingleRead;
        }

        command = command with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        var streamed = await handle.Connector.StreamingExecutor.StreamAsync(handle.Session, command, sink, cancellationToken);
        if (streamed.IsSuccess)
        {
            return null;
        }

        return streamed.IsCancelled ? Result<AggregateResult>.Cancelled() : streamed.Error!;
    }

    private static bool Allows(BrowseValueKind kind, AggregateFunction function) => function switch
    {
        AggregateFunction.Sum or AggregateFunction.Average => kind is BrowseValueKind.Integer or BrowseValueKind.Decimal,
        AggregateFunction.Min or AggregateFunction.Max =>
            kind is BrowseValueKind.Integer or BrowseValueKind.Decimal or BrowseValueKind.Text or BrowseValueKind.DateTime,
        AggregateFunction.Distinct => kind != BrowseValueKind.Binary,
        _ => true,
    };

    private sealed class CollectSink(int maxRows) : IRowSink
    {
        public List<object?[]> Rows { get; } = [];

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            Rows.Add([.. row]);
            return ValueTask.FromResult(Rows.Count < maxRows);
        }
    }

    private sealed class AggregateSink(IRowAggregatorFactory factory, AggregateSpec spec, IProgress<OperationProgress>? progress) : IRowSink
    {
        private long _rows;

        public IRowAggregator? Aggregator { get; private set; }

        public Error? Failure { get; private set; }

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            var created = factory.Create([.. columns.Select(c => c.Name)], spec);
            if (created.IsFailure)
            {
                Failure = created.Error;
            }
            else
            {
                Aggregator = created.Value;
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            if (Aggregator is null || !Aggregator.Add(row))
            {
                return ValueTask.FromResult(false);
            }

            if (++_rows % ProgressEveryRows == 0)
            {
                progress?.Report(new OperationProgress("reading", _rows, null, null));
            }

            return ValueTask.FromResult(true);
        }
    }
}
