using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Runs one SQL <c>SELECT</c> of the NoSQL API (ADR-MDA-038). <see cref="SingleReadGuard"/> refuses anything else before the text leaves
/// the process (the query API cannot write anyway). Cosmos queries belong to a container: it is the identifier after <c>FROM</c>
/// (<c>SELECT * FROM items i WHERE i.qty &gt; @q</c>) or, for the page of a table, the reserved parameter <see cref="ContainerParameter"/>.
/// Named parameters (<c>@name</c>) are bound as parameters. Results are read through the stream iterator (JSON), page by page.
/// </summary>
internal sealed partial class CosmosDbQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Reserved parameter: the container to query, when the text does not name it.</summary>
    internal const string ContainerParameter = "mda_container";

    /// <summary>Most rows an interactive result keeps.</summary>
    internal const int MaxRows = 10_001;

    private const int PageSize = 1_000;

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        var started = Stopwatch.GetTimestamp();
        var documents = new List<JsonElement>();
        var read = await ReadAsync(
            session, command,
            page =>
            {
                documents.AddRange(page.Take(MaxRows - documents.Count));
                return Task.FromResult(documents.Count < MaxRows);
            },
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<QueryExecutionResult>.Cancelled() : read.Error!;
        }

        var (columns, rows) = Tabulate(documents);
        return new QueryExecutionResult([new QueryResultSet(columns, EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        long count = 0;
        var stopped = false;
        var begun = false;
        var read = await ReadAsync(
            session, command,
            async page =>
            {
                // The columns come from the first page; later pages keep that shape.
                var (columns, rows) = Tabulate(page);
                if (!begun)
                {
                    await sink.BeginAsync(columns, cancellationToken).ConfigureAwait(false);
                    begun = true;
                }

                foreach (var row in rows)
                {
                    count++;
                    if (!await sink.WriteRowAsync([.. row], cancellationToken).ConfigureAwait(false))
                    {
                        stopped = true;
                        return false;
                    }
                }

                return true;
            },
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<StreamSummary>.Cancelled() : read.Error!;
        }

        return new StreamSummary(count, stopped);
    }

    /// <summary>The identifier after the first top-level <c>FROM</c> (the container), or null.</summary>
    internal static string? ContainerOf(string text)
    {
        var match = FromClause().Match(text);
        return match.Success ? match.Groups["name"].Value : null;
    }

    internal static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<JsonElement> documents)
    {
        if (documents.Count > 0 && documents.All(d => d.ValueKind == JsonValueKind.Object))
        {
            return CosmosDbRows.Tabulate(documents);
        }

        // SELECT VALUE ... : one column of values (objects and arrays as JSON text).
        var values = documents.Select(d => (IReadOnlyList<object?>)new[] { CosmosDbRows.ToClr(d) }).ToList();
        var types = values.Select(v => v[0]?.GetType()).Distinct().ToList();
        var clr = types is [{ } single] ? single : typeof(string);
        if (clr == typeof(string))
        {
            values = [.. values.Select(v => (IReadOnlyList<object?>)new[] { v[0] is null ? null : Convert.ToString(v[0], CultureInfo.InvariantCulture) })];
        }

        return ([new ColumnDefinition("value", documents.Count == 0 ? "null" : CosmosDbRows.TypeName(documents[0]), clr, true)], values);
    }

    private static async Task<Result<Unit>> ReadAsync(
        IDatabaseSession session, DatabaseCommand command, Func<IReadOnlyList<JsonElement>, Task<bool>> onPage, CancellationToken cancellationToken)
    {
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        if (!cosmos.IsOpen)
        {
            return CosmosDbErrors.SessionClosed;
        }

        if (!SingleReadGuard.IsSingleRead(command.Text, "SELECT"))
        {
            return CosmosDbErrors.OnlyReads;
        }

        if (string.IsNullOrWhiteSpace(cosmos.Database))
        {
            return CosmosDbErrors.DatabaseRequired;
        }

        var text = command.Text.Trim().TrimEnd(';');
        var container = command.Parameters.TryGetValue(ContainerParameter, out var named) ? named as string : ContainerOf(text);
        if (string.IsNullOrEmpty(container))
        {
            return CosmosDbErrors.ContainerRequired;
        }

        var definition = new QueryDefinition(text);
        foreach (var (name, value) in command.Parameters.Where(p => p.Key != ContainerParameter))
        {
            definition = definition.WithParameter("@" + name, value);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (command.TimeoutSeconds is > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds.Value));
        }

        try
        {
            using var iterator = cosmos.Client.GetContainer(cosmos.Database, container)
                .GetItemQueryStreamIterator(definition, requestOptions: new QueryRequestOptions { MaxItemCount = PageSize });
            while (iterator.HasMoreResults)
            {
                using var response = await iterator.ReadNextAsync(timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return CosmosDbErrors.FromStatus(response.StatusCode, response.ErrorMessage);
                }

                using var document = await JsonDocument.ParseAsync(response.Content, cancellationToken: timeout.Token).ConfigureAwait(false);
                var page = document.RootElement.TryGetProperty("Documents", out var documents)
                    ? documents.EnumerateArray().Select(d => d.Clone()).ToList()
                    : [];
                if (!await onPage(page).ConfigureAwait(false))
                {
                    break;
                }
            }

            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    [GeneratedRegex(@"\bFROM\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FromClause();

    private static async IAsyncEnumerable<IReadOnlyList<object?>> EnumerateAsync(List<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
