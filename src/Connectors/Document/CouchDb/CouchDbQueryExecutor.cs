using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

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

    /// <summary>The Mango request body of a <c>find</c>: <c>{"selector":..,"fields":[..],"sort":[{..}],"skip":n,"limit":n}</c>.</summary>
    internal static string BuildMango(DocumentCommand request, int? limitOverride = null, bool idOnly = false, int? skipOverride = null)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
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

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Columns are the fields in order of first appearance (<c>_id</c> first); a field with mixed types is shown as text.</summary>
    internal static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<JsonElement> documents)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in documents.Where(d => d.ValueKind == JsonValueKind.Object))
        {
            foreach (var property in document.EnumerateObject())
            {
                if (seen.Add(property.Name))
                {
                    names.Add(property.Name);
                }
            }
        }

        names.Sort((a, b) => a == "_id" ? -1 : b == "_id" ? 1 : 0);
        var index = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<object?>>(documents.Count);
        var types = new HashSet<Type>?[names.Count];
        var jsonTypes = new string?[names.Count];
        foreach (var document in documents.Where(d => d.ValueKind == JsonValueKind.Object))
        {
            var row = new object?[names.Count];
            foreach (var property in document.EnumerateObject())
            {
                var i = index[property.Name];
                var value = ToClr(property.Value);
                row[i] = value;
                if (value is not null)
                {
                    (types[i] ??= []).Add(value.GetType());
                    var name = TypeName(property.Value);
                    jsonTypes[i] = jsonTypes[i] is null || jsonTypes[i] == name ? name : "mixed";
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
                    ((object?[])row)[i] = row[i] is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : row[i]?.ToString();
                }
            }

            columns.Add(new ColumnDefinition(names[i], jsonTypes[i] ?? "null", single ?? typeof(string), true));
        }

        return (columns, rows);
    }

    internal static object? ToClr(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var l) ? l : value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    internal static string TypeName(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => value.TryGetInt64(out _) ? "int64" : "double",
        JsonValueKind.True or JsonValueKind.False => "bool",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        _ => "null",
    };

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
            var (columns, rows) = Tabulate(documents);
            return Done(columns, rows, started);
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

    private static Result<QueryExecutionResult> Done(List<ColumnDefinition> columns, List<IReadOnlyList<object?>> rows, long started) =>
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
