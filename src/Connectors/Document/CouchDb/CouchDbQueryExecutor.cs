using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Runs the read-only document commands over Mango (ADR-MDA-034). The text is validated by <see cref="DocumentCommand.Parse"/>:
/// only <c>find</c> and <c>countDocuments</c> exist, and the only request that is not a GET is the <c>_find</c> query, which reads.
/// Columns are the top-level fields of the documents read.
/// </summary>
internal sealed class CouchDbQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Most documents a filtered count looks at.</summary>
    internal const int MaxCounted = 100_000;

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        if (!couch.IsOpen)
        {
            return CouchDbErrors.SessionClosed;
        }

        var parsed = DocumentCommand.Parse(command.Text);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var request = parsed.Value;
        var started = Stopwatch.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (command.TimeoutSeconds is > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds.Value));
        }

        try
        {
            return request.Kind == DocumentCommandKind.Count
                ? await CountAsync(couch, request, started, timeout.Token).ConfigureAwait(false)
                : await FindAsync(couch, request, started, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken) =>
        RowPipeline.StreamBufferedAsync(this, session, command, sink, cancellationToken);

    /// <summary>The Mango request body of a <c>find</c>: <c>{"selector":..,"fields":[..],"sort":[{..}],"skip":n,"limit":n}</c>.</summary>
    internal static string BuildMango(DocumentCommand request, int? limitOverride = null, bool idOnly = false, int? skipOverride = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WritePropertyName("selector");
            if (request.Filter is null)
            {
                json.WriteStartObject();
                json.WriteEndObject();
            }
            else
            {
                using var filter = JsonDocument.Parse(request.Filter);
                filter.RootElement.WriteTo(json);
            }

            if (idOnly)
            {
                json.WriteStartArray("fields");
                json.WriteStringValue("_id");
                json.WriteEndArray();
            }
            else if (request.Projection is not null)
            {
                using var projection = JsonDocument.Parse(request.Projection);
                json.WriteStartArray("fields");
                foreach (var field in projection.RootElement.EnumerateObject().Where(p => p.Value.ValueKind is JsonValueKind.Number && p.Value.GetDouble() != 0
                    || p.Value.ValueKind == JsonValueKind.True))
                {
                    json.WriteStringValue(field.Name);
                }

                json.WriteEndArray();
            }

            if (request.Sort is not null && !idOnly)
            {
                using var sort = JsonDocument.Parse(request.Sort);
                json.WriteStartArray("sort");
                foreach (var field in sort.RootElement.EnumerateObject())
                {
                    json.WriteStartObject();
                    json.WriteString(field.Name, field.Value.ValueKind == JsonValueKind.Number && field.Value.GetDouble() < 0 ? "desc" : "asc");
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            json.WriteNumber("skip", skipOverride ?? request.Skip);
            json.WriteNumber("limit", limitOverride ?? request.Limit);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static async Task<Result<QueryExecutionResult>> FindAsync(CouchDbSession session, DocumentCommand request, long started, CancellationToken cancellationToken)
    {
        var database = request.Collection;
        var response = await CouchDbHttp.FindAsync(session.Client, database, BuildMango(request), cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            var documents = response.Value.RootElement.TryGetProperty("docs", out var docs)
                ? docs.EnumerateArray().Select(d => d.Clone()).ToList()
                : [];
            var (columns, rows) = JsonTable.TabulateObjects(documents, "_id");
            // The id of each row, to open its document (ADR-MDA-099); a projection may leave it out.
            var ids = documents.Select(d => d.TryGetProperty("_id", out var id) ? id.GetString() : null).ToArray();
            return Done(columns, rows, started, ids);
        }
    }

    private static async Task<Result<QueryExecutionResult>> CountAsync(CouchDbSession session, DocumentCommand request, long started, CancellationToken cancellationToken)
    {
        long count = 0;
        if (request.Filter is null)
        {
            var info = await CouchDbHttp.GetAsync(session.Client, Uri.EscapeDataString(request.Collection), cancellationToken).ConfigureAwait(false);
            if (info.IsFailure)
            {
                return info.Error!;
            }

            using (info.Value)
            {
                count = info.Value.RootElement.TryGetProperty("doc_count", out var c) ? c.GetInt64() : 0;
            }

            // doc_count also counts design documents (the Mango indexes), which _find never returns.
            var design = await CouchDbHttp.GetAsync(session.Client, Uri.EscapeDataString(request.Collection) + "/_design_docs?limit=0", cancellationToken).ConfigureAwait(false);
            if (design.IsSuccess)
            {
                using (design.Value)
                {
                    count -= design.Value.RootElement.TryGetProperty("total_rows", out var rows) ? rows.GetInt64() : 0;
                }
            }
        }
        else
        {
            // Mango has no count: the matching ids are read in pages, up to MaxCounted.
            var skip = 0;
            while (count < MaxCounted)
            {
                var page = await CouchDbHttp.FindAsync(
                    session.Client, request.Collection, BuildMango(request, 1_000, idOnly: true, skipOverride: skip), cancellationToken).ConfigureAwait(false);
                if (page.IsFailure)
                {
                    return page.Error!;
                }

                using (page.Value)
                {
                    var found = page.Value.RootElement.TryGetProperty("docs", out var docs) ? docs.GetArrayLength() : 0;
                    count += found;
                    skip += found;
                    if (found < 1_000)
                    {
                        break;
                    }
                }
            }
        }

        return Done([new("count", "int64", typeof(long), false)], [[count]], started);
    }

    private static Result<QueryExecutionResult> Done(
        List<ColumnDefinition> columns, List<IReadOnlyList<object?>> rows, long started, IReadOnlyList<string?>? ids = null) =>
        new QueryExecutionResult(
            [QueryResultSet.FromRows(columns, rows) with { RowIds = ids }], null, Stopwatch.GetElapsedTime(started), null);
}
