using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataBrowsing;

// The read in streaming brings whole values, so no other SQL is needed than the one that reads the rows of a filter.
internal sealed class ReadCellValueUseCase(ISessionManager sessions) : IReadCellValueUseCase
{
    public async Task<Result<object?>> ExecuteAsync(
        Guid sessionId, string objectId, string column, IReadOnlyList<object?> key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.StreamingExecutor is not { } executor)
        {
            return Error.Unsupported("data.value_unsupported", "The whole value cannot be read here.");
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
                var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, objectId, null, linked.Token);
                if (loaded.IsFailure)
                {
                    return loaded.IsCancelled ? Result<object?>.Cancelled() : loaded.Error!;
                }

                var keys = loaded.Value.Where(c => c.IsPrimaryKey).ToList();
                var index = loaded.Value.Select(c => c.Name).ToList().IndexOf(column);
                if (keys.Count == 0 || keys.Count != key.Count || index < 0)
                {
                    return Error.Validation("edit.key_invalid", "The row key is missing.");
                }

                var columns = loaded.Value.Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey, c.Kind)).ToArray();
                var filters = keys.Select((c, i) => new BrowseFilter(c.Name, BrowseOperator.Equals, key[i])).ToArray();
                var command = handle.Connector.DataBrowser.BuildReadAllCommand(
                    new DataPageQuery(objectId, columns, [], filters, PageSize: 1, AfterKey: null, Offset: 0));
                if (command.IsFailure)
                {
                    return command.Error!;
                }

                var sink = new OneValue(index);
                var read = await executor.StreamAsync(handle.Session, command.Value, sink, linked.Token);
                if (read.IsFailure)
                {
                    return read.IsCancelled ? Result<object?>.Cancelled() : read.Error!;
                }

                if (!sink.Found)
                {
                    return Error.NotFound("data.row_not_matched", "The row no longer exists.");
                }

                return sink.Value is byte[] { Length: > EditLimits.MaxLobBytes }
                    || (sink.Value is string text && Encoding.UTF8.GetByteCount(text) > EditLimits.MaxLobBytes)
                    ? Error.Validation("edit.value_too_large", "The value is larger than 16 MiB.")
                    : Result<object?>.Success(sink.Value);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<object?>.Cancelled();
            }
        }
    }

    private sealed class OneValue(int index) : IRowSink
    {
        public bool Found { get; private set; }

        public object? Value { get; private set; }

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            Found = true;
            Value = row[index];
            return ValueTask.FromResult(false);
        }
    }
}
