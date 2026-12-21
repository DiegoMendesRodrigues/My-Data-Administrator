using System.Diagnostics;
using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Runs the read-only document commands (ADR-MDA-023). The text is validated by <see cref="DocumentCommand.Parse"/>: only
/// <c>find</c> and <c>countDocuments</c> exist, so nothing here can write. Columns are the top-level fields of the documents read.
/// </summary>
internal sealed class MongoDbQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        if (!mongo.IsOpen)
        {
            return MongoDbErrors.SessionClosed;
        }

        var parsed = DocumentCommand.Parse(command.Text);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var request = parsed.Value;
        var databaseName = request.Database ?? mongo.Database;
        if (databaseName is null)
        {
            return MongoDbErrors.DatabaseRequired;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            var collection = mongo.Client.GetDatabase(databaseName).GetCollection<BsonDocument>(request.Collection);
            var filter = request.Filter is null ? FilterDefinition<BsonDocument>.Empty : new BsonDocumentFilterDefinition<BsonDocument>(BsonDocument.Parse(request.Filter));
            var maxTime = command.TimeoutSeconds is > 0 ? TimeSpan.FromSeconds(command.TimeoutSeconds.Value) : (TimeSpan?)null;
            if (request.Kind == DocumentCommandKind.Count)
            {
                var count = await collection.CountDocumentsAsync(filter, new CountOptions { MaxTime = maxTime }, cancellationToken).ConfigureAwait(false);
                var columns = new List<ColumnDefinition> { new("count", "int64", typeof(long), false) };
                return Result(columns, [[count]], started);
            }

            var options = new FindOptions<BsonDocument>
            {
                Skip = request.Skip,
                Limit = request.Limit,
                MaxTime = maxTime,
                Projection = request.Projection is null ? null : new BsonDocumentProjectionDefinition<BsonDocument, BsonDocument>(BsonDocument.Parse(request.Projection)),
                Sort = request.Sort is null ? null : new BsonDocumentSortDefinition<BsonDocument>(BsonDocument.Parse(request.Sort)),
            };
            using var cursor = await collection.FindAsync(filter, options, cancellationToken).ConfigureAwait(false);
            var documents = new List<BsonDocument>();
            while (await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
            {
                documents.AddRange(cursor.Current);
            }

            var (definitions, rows) = Tabulate(documents);
            return Result(definitions, rows, started);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var executed = await ExecuteAsync(session, command, null, cancellationToken).ConfigureAwait(false);
        if (executed.IsFailure)
        {
            return executed.IsCancelled ? Result<StreamSummary>.Cancelled() : executed.Error!;
        }

        var set = executed.Value.ResultSets[0];
        await sink.BeginAsync(set.Columns, cancellationToken).ConfigureAwait(false);
        long count = 0;
        await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            count++;
            if (!await sink.WriteRowAsync([.. row], cancellationToken).ConfigureAwait(false))
            {
                return new StreamSummary(count, true);
            }
        }

        return new StreamSummary(count, false);
    }

    /// <summary>Columns are the fields in order of first appearance (<c>_id</c> first); a field with mixed types is shown as text.</summary>
    internal static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<BsonDocument> documents)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            foreach (var element in document.Elements)
            {
                if (seen.Add(element.Name))
                {
                    names.Add(element.Name);
                }
            }
        }

        var index = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<object?>>(documents.Count);
        var types = new HashSet<Type>?[names.Count];
        var bsonTypes = new string?[names.Count];
        foreach (var document in documents)
        {
            var row = new object?[names.Count];
            foreach (var element in document.Elements)
            {
                var i = index[element.Name];
                var value = MongoDbValues.ToClr(element.Value);
                row[i] = value;
                if (value is not null)
                {
                    (types[i] ??= []).Add(value.GetType());
                    var name = MongoDbValues.TypeName(element.Value);
                    bsonTypes[i] = bsonTypes[i] is null || bsonTypes[i] == name ? name : "mixed";
                }
            }

            rows.Add(row);
        }

        var columns = new List<ColumnDefinition>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var single = types[i] is { Count: 1 } set ? set.First() : null;
            if (types[i] is { Count: > 1 })
            {
                foreach (var row in rows)
                {
                    ((object?[])row)[i] = MongoDbValues.ToText(row[i]);
                }
            }

            columns.Add(new ColumnDefinition(names[i], bsonTypes[i] ?? "null", single ?? typeof(string), true));
        }

        return (columns, rows);
    }

    private static Result<QueryExecutionResult> Result(List<ColumnDefinition> columns, List<IReadOnlyList<object?>> rows, long started) =>
        new QueryExecutionResult([new QueryResultSet(columns, EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> EnumerateAsync(List<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
