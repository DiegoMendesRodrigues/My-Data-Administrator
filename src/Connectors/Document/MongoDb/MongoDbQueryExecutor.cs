using System.Diagnostics;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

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
            // Each row keeps its _id with its own type, so that it is never read back from the text of the grid (ADR-MDA-080).
            var ids = documents
                .Select(d => d.TryGetValue("_id", out var id) ? new BsonDocument("_id", id).ToJson(IdWriter) : null)
                .ToArray();
            return Result(definitions, rows, started, ids);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken) =>
        RowPipeline.StreamBufferedAsync(this, session, command, sink, cancellationToken);

    /// <summary>Columns are the fields in order of first appearance (<c>_id</c> first); a field with mixed types is shown as text.</summary>
    internal static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<BsonDocument> documents) =>
        DocumentTable.Tabulate(documents, static d => d.Elements.Select(e => (e.Name, e.Value)), MongoDbValues.ToClr, MongoDbValues.TypeName);

    private static readonly JsonWriterSettings IdWriter = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    private static Result<QueryExecutionResult> Result(
        List<ColumnDefinition> columns, List<IReadOnlyList<object?>> rows, long started, IReadOnlyList<string?>? ids = null) =>
        new QueryExecutionResult(
            [QueryResultSet.FromRows(columns, rows) with { RowIds = ids }], null, Stopwatch.GetElapsedTime(started), null);
}
