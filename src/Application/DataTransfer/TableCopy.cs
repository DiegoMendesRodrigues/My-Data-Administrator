using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>A source column and the target column it goes to.</summary>
internal sealed record MappedColumn(BrowseColumnDto Source, BrowseColumnDto Target);

/// <summary>What stopped a <see cref="TransferSink"/>.</summary>
internal sealed record SinkFatal(string Code, string Message, long? Row, bool ConnectionLost = false)
{
    /// <summary>Category of what the database refused.</summary>
    public ErrorCategory Category { get; init; } = ErrorCategory.Provider;
}

/// <summary>The keys the target already has, to leave those rows of the source out (ADR-MDA-082).</summary>
/// <param name="comparison">Normalizes and hashes the key columns, whatever the two databases call their types.</param>
/// <param name="keyPositions">Where each key column is in the row of the source.</param>
/// <param name="keys">Hashes of the keys of the target.</param>
internal sealed class ExistingKeys(IRowComparison comparison, IReadOnlyList<int> keyPositions, IReadOnlySet<UInt128> keys)
{
    /// <summary>Whether the target has the key of this row; null when a value has no safe equivalence.</summary>
    public bool? Contains(object?[] row)
    {
        var key = new object?[keyPositions.Count];
        for (var i = 0; i < key.Length; i++)
        {
            key[i] = row[keyPositions[i]];
        }

        return comparison.TryHash(key, fromSource: true, out var hashes, out _) ? keys.Contains(hashes.Key) : null;
    }
}

/// <summary>A table to copy between two open sessions.</summary>
internal sealed record TableCopyJob(
    string SourceId,
    string TargetId,
    IReadOnlyList<MappedColumn> Columns,
    IReadOnlyList<string> TargetColumns,
    string? IdentityColumn,
    long Rows);

/// <summary>What the transfer of a table, the copy of a database and the batch transfer share.</summary>
internal static class TableCopy
{
    /// <summary>Rows gathered before a multi-row INSERT, unless the database takes fewer.</summary>
    public const int BatchRows = 500;

    /// <summary>
    /// Whether two sessions look at the same database. A session without a database of its own counts as any of its
    /// connection, on the safe side.
    /// </summary>
    public static bool SameDatabase(ConnectionContext source, ConnectionContext target) =>
        source.ConnectionId == target.ConnectionId
        && (source.DatabaseOrCatalog is null || target.DatabaseOrCatalog is null
            || string.Equals(source.DatabaseOrCatalog, target.DatabaseOrCatalog, StringComparison.OrdinalIgnoreCase));

    /// <summary>Where the dialect has no schemas the tree still shows the database (MySQL) or "main" (SQLite) above the table.</summary>
    public static string? IdOf(IReadOnlyList<TableRefDto> refs, string? tableSchema, string name, string? database)
    {
        var named = refs.Where(r => string.Equals(r.Name, name, StringComparison.Ordinal)).ToList();
        var schema = tableSchema ?? database;
        var found = named.Where(r => string.Equals(r.Schema, schema, StringComparison.Ordinal)).ToList();
        if (found.Count == 0 && tableSchema is null)
        {
            found = [.. named.Where(r => r.Schema is null or "main")];
        }

        return found.Count == 1 ? found[0].ObjectId : null;
    }

    internal static Result<IReadOnlyList<MappedColumn>> ResolveMapping(
        IReadOnlyList<TransferColumnMapping>? requested, IReadOnlyList<BrowseColumnDto> source, IReadOnlyList<BrowseColumnDto> target)
    {
        var pairs = requested ?? [.. source
            .Select(s => (Source: s, Target: target.FirstOrDefault(t => string.Equals(t.Name, s.Name, StringComparison.OrdinalIgnoreCase))))
            .Where(p => p.Target is not null)
            .Select(p => new TransferColumnMapping(p.Source.Name, p.Target!.Name))];
        if (pairs.Count == 0)
        {
            return Error.Validation("transfer.mapping_invalid", "No column has the same name in the two tables: map the columns.");
        }

        var seenSource = new HashSet<string>(StringComparer.Ordinal);
        var seenTarget = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<MappedColumn>();
        foreach (var pair in pairs)
        {
            var s = source.FirstOrDefault(c => c.Name == pair.SourceColumn);
            var t = target.FirstOrDefault(c => c.Name == pair.TargetColumn);
            if (s is null || t is null || !seenSource.Add(s.Name) || !seenTarget.Add(t.Name))
            {
                return Error.Validation("transfer.mapping_invalid", "The column mapping is not valid.");
            }

            result.Add(new MappedColumn(s, t));
        }

        return result;
    }

    internal static async Task<Result<long>> CountAsync(
        SessionHandle handle, string objectId, IStatementClassifier classifier, QueryExecutionLimits limits, CancellationToken cancellationToken)
    {
        var quoted = handle.Connector.LiteralFormatter.QuoteObject(objectId);
        if (quoted is null)
        {
            return Error.Validation("transfer.object_invalid", "The table is not valid.");
        }

        var command = new DatabaseCommand("SELECT COUNT(*) FROM " + quoted, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, true);
        if (classifier.Classify(handle.Context.DialectKey, command.Text) != StatementIntent.Read)
        {
            return new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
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
                var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, linked.Token);
                if (run.IsFailure)
                {
                    return run.IsCancelled ? Result<long>.Cancelled() : run.Error!;
                }

                foreach (var set in run.Value.ResultSets)
                {
                    await foreach (var row in set.Rows.WithCancellation(linked.Token))
                    {
                        return row.Count > 0 && row[0] is { } cell
                            ? System.Convert.ToInt64(cell, CultureInfo.InvariantCulture)
                            : 0L;
                    }
                }

                return 0L;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<long>.Cancelled();
            }
        }
    }

    public static async Task RollbackAsync(SessionHandle target, bool transactional)
    {
        if (transactional)
        {
            await SessionTransactions.RollbackQuietlyAsync(target.Session);
        }
    }

    /// <summary>Deletes every row of a table, inside whatever transaction the session has open.</summary>
    public static async Task<Error?> EmptyAsync(SessionHandle target, string objectId, QueryExecutionLimits limits, CancellationToken cancellationToken)
    {
        var quoted = target.Connector.LiteralFormatter.QuoteObject(objectId);
        return quoted is null
            ? new Error("transfer.object_invalid", "The table is not valid.", ErrorCategory.Validation)
            : await RunAsync(target, new DatabaseCommand("DELETE FROM " + quoted, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false), limits, cancellationToken);
    }

    /// <summary>
    /// A table that is not being replaced and points at one that is: emptying would delete its rows with them (ON DELETE CASCADE)
    /// or be refused.
    /// </summary>
    public static SchemaTable? ReferencedBy(SchemaSnapshot schema, IReadOnlySet<string> emptied, Func<SchemaTable, bool> included) =>
        schema.Tables.FirstOrDefault(x => !included(x) && x.ForeignKeys.Any(k => emptied.Contains(k.ReferencedTable)));

    public static async Task<Error?> RunAsync(SessionHandle target, DatabaseCommand command, QueryExecutionLimits limits, CancellationToken cancellationToken)
    {
        var run = await target.Connector.QueryExecutor.ExecuteAsync(
            target.Session, command with { TimeoutSeconds = command.TimeoutSeconds ?? limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
        return run.IsCancelled ? Error.Cancelled : run.IsFailure ? run.Error : null;
    }

    /// <summary>Streams one table into another in batches, moving the identity or sequence where the database needs it.</summary>
    public static async Task<(long Rows, long ZeroDates, Error? Failure)> CopyAsync(
        SessionHandle source,
        SessionHandle target,
        TableCopyJob job,
        IStatementClassifier classifier,
        QueryExecutionLimits limits,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var browse = source.Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(
            job.SourceId, [.. job.Columns.Select(m => new BrowseColumn(m.Source.Name, m.Source.IsPrimaryKey, m.Source.Kind))], [], [], PageSize: 1, AfterKey: null, Offset: 0));
        if (browse.IsFailure)
        {
            return (0, 0, browse.Error);
        }

        var read = browse.Value with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(source.Context.DialectKey, read.Text) != StatementIntent.Read)
        {
            return (0, 0, new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider));
        }

        var editTarget = new DataEditTarget(job.TargetId, job.TargetColumns, []);
        var (before, after) = job.IdentityColumn is { } identity
            ? target.Connector.DataEditor.BuildIdentityCommands(editTarget, identity)
            : (null, null);
        var sink = new TransferSink(target, editTarget, job.Columns, limits.DefaultCommandTimeoutSeconds, BatchRows, null, job.Rows, progress);

        // SET IDENTITY_INSERT belongs to the session and survives a rollback: it is turned off whatever happens.
        var turnOff = before is not null;
        try
        {
            if (before is not null && await RunAsync(target, before, limits, cancellationToken) is { } refused)
            {
                turnOff = false;
                return (0, 0, refused);
            }

            var streamed = await source.Connector.StreamingExecutor.StreamAsync(source.Session, read, sink, cancellationToken);
            if (streamed.IsFailure && sink.Fatal is null)
            {
                return (0, 0, streamed.IsCancelled ? Error.Cancelled : streamed.Error);
            }

            await sink.FlushAsync(cancellationToken);
            if (sink.Fatal is { } fatal)
            {
                return (0, 0, new Error(fatal.Code, fatal.Message, fatal.ConnectionLost ? ErrorCategory.Network : ErrorCategory.Provider));
            }

            if (before is null && after is not null && await RunAsync(target, after, limits, cancellationToken) is { } sequence)
            {
                return (0, 0, sequence);
            }

            return (sink.Inserted, sink.ZeroDates, null);
        }
        finally
        {
            if (turnOff && after is not null)
            {
                await RunAsync(target, after, limits, CancellationToken.None);
            }
        }
    }
}

/// <summary>Receives the rows of the source, converts them to the target's types and writes them in batches.</summary>
internal sealed class TransferSink(
    SessionHandle target,
    DataEditTarget editTarget,
    IReadOnlyList<MappedColumn> mapped,
    int timeoutSeconds,
    int batchRows,
    long? maxRows,
    long totalRows,
    IProgress<OperationProgress>? progress,
    ExistingKeys? existing = null) : IRowSink
{
    private const int ProgressEveryRows = 1_000;

    private readonly string[] _targetNames = [.. mapped.Select(m => m.Target.Name)];
    private readonly List<IReadOnlyList<object?>> _batch = [];
    private readonly int _rowsPerInsert = Math.Max(1, Math.Min(batchRows, target.Connector.DataEditor.MaxRowsPerInsert(mapped.Count)));
    private long _batchFirstRow;

    public SinkFatal? Fatal { get; private set; }

    public long Read { get; private set; }

    public long Inserted { get; private set; }

    /// <summary>Rows left out because the target already has their key.</summary>
    public long Skipped { get; private set; }

    /// <summary>MySQL zero dates (0000-00-00) written as NULL.</summary>
    public long ZeroDates { get; private set; }

    public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        if (columns.Count != mapped.Count)
        {
            Fatal = new SinkFatal("transfer.columns_mismatch", "The source returned other columns than the mapping.", null);
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
    {
        if (Fatal is not null || (maxRows is { } max && Read >= max))
        {
            return false;
        }

        Read++;
        if (existing?.Contains(row) is var found && existing is not null)
        {
            if (found is null)
            {
                Fatal = new SinkFatal("transfer.key_not_comparable", "A key value cannot be compared with the target; nothing was kept.", Read);
                return false;
            }

            if (found.Value)
            {
                Skipped++;
                if (Read % ProgressEveryRows == 0)
                {
                    progress?.Report(new OperationProgress("transfer", Read, totalRows, null));
                }

                return true;
            }
        }

        var values = new object?[mapped.Count];
        for (var i = 0; i < values.Length; i++)
        {
            if (TransferValues.IsUnreadable(row[i], mapped[i].Source.Kind))
            {
                Fatal = new SinkFatal(TransferValues.UnreadableCode, "A value of the source could not be read by the driver and was not copied.", Read);
                return false;
            }

            var (value, code) = TransferValues.Convert(row[i], mapped[i].Target.Kind, mapped[i].Target.DataType);
            if (code is not null)
            {
                var reason = code == TransferValues.SpatialCode
                    ? "Spatial columns are not copied between databases; nothing was kept."
                    : "A value does not fit the type of its target column; nothing was kept.";
                Fatal = new SinkFatal(code, reason, Read);
                return false;
            }

            values[i] = value;
            if (value is null && row[i] is string text && TransferValues.IsZeroDate(text))
            {
                ZeroDates++;
            }
        }

        if (_batch.Count == 0)
        {
            _batchFirstRow = Read;
        }

        _batch.Add(values);
        if (_batch.Count >= _rowsPerInsert)
        {
            await FlushAsync(cancellationToken);
        }

        if (Read % ProgressEveryRows == 0)
        {
            progress?.Report(new OperationProgress("transfer", Read, totalRows, null));
        }

        return Fatal is null;
    }

    /// <summary>Writes the rows gathered so far as one multi-row INSERT (ADR-MDA-022).</summary>
    public async ValueTask FlushAsync(CancellationToken cancellationToken)
    {
        if (_batch.Count == 0 || Fatal is not null)
        {
            return;
        }

        var count = _batch.Count;
        var built = target.Connector.DataEditor.BuildInsertBatch(editTarget, _targetNames, _batch);
        _batch.Clear();
        if (built.IsFailure)
        {
            Fatal = new SinkFatal(built.Error!.Code, built.Error.Message, _batchFirstRow);
            return;
        }

        var executed = await target.Connector.QueryExecutor.ExecuteAsync(target.Session, built.Value with { TimeoutSeconds = timeoutSeconds }, null, cancellationToken);
        if (executed.IsCancelled)
        {
            // Also when the server cancelled it (statement_timeout, an administrator) and the token was never used.
            throw new OperationCanceledException(cancellationToken);
        }

        if (executed.IsFailure)
        {
            Fatal = new SinkFatal(executed.Error!.Code, executed.Error.Message, _batchFirstRow, ConnectionLoss.Is(executed.Error))
            {
                Category = executed.Error.Category,
            };
            return;
        }

        if (executed.Value.RowsAffected != count)
        {
            Fatal = new SinkFatal("transfer.row_not_inserted", "The database did not insert exactly the rows sent.", _batchFirstRow);
            return;
        }

        Inserted += count;
    }
}
