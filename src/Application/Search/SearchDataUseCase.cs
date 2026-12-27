using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Application.Search;

/// <summary>
/// Search of a text in the rows of the tables of a database (RF-MDA-016, ADR-MDA-074): one <c>SELECT</c> per table, with the
/// term as a parameter, checked by the classifier, on a session of its own. Nothing is cut silently: a table that fails, takes
/// too long or has more findings than shown is listed as not searched. The term and the values are never logged or stored.
/// </summary>
internal sealed class SearchDataUseCase(
    ISessionManager sessions,
    IConnectionProfileRepository profiles,
    IStatementClassifier classifier,
    TimeProvider timeProvider) : ISearchDataUseCase
{
    /// <summary>Name of the flag columns the command adds, one per searched column.</summary>
    private const string FlagPrefix = "mda_m";

    private const int SnippetLength = 120;
    private const int SnippetLead = 40;
    private const int KeyValueLength = 60;

    public async Task<Result<DataSearchPlanDto>> PlanAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new Domain.Common.SessionId(sessionId), out var current))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!current.Capabilities.GetState(CapabilityKeys.DataBrowse).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataBrowse);
        }

        return await SearchSession.RunAsync<DataSearchPlanDto>(
            sessions,
            profiles,
            sessionId,
            async (handle, token) =>
            {
                var listed = await TableWalk.ListAsync(handle, token);
                if (listed.IsFailure)
                {
                    return listed.IsCancelled ? Result<DataSearchPlanDto>.Cancelled() : listed.Error!;
                }

                // Where a database is not a level above its schemas (MySQL), only the one of the session is searched.
                var tables = listed.Value;
                var database = handle.Session.Descriptor.Database ?? handle.Context.DatabaseOrCatalog;
                if (!handle.Connector.Descriptor.HasSchemas && database is { Length: > 0 }
                    && tables.Any(t => string.Equals(t.Schema, database, StringComparison.OrdinalIgnoreCase)))
                {
                    tables = [.. tables.Where(t => string.Equals(t.Schema, database, StringComparison.OrdinalIgnoreCase))];
                }

                var estimates = await EstimateAsync(handle, token);
                return new DataSearchPlanDto(
                    [.. tables.Select(t => new SearchTableDto(
                        t.ObjectId, t.Schema, t.Name, estimates.TryGetValue((t.Schema ?? string.Empty, t.Name), out var rows) ? rows : null))],
                    handle.Context.Environment,
                    handle.Connector.Descriptor.Family == "Document");
            },
            cancellationToken);
    }

    public async Task<Result<DataSearchDto>> ExecuteAsync(
        DataSearchRequest request,
        IProgress<OperationProgress>? progress,
        IProgress<IReadOnlyList<DataFindingDto>>? found,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrEmpty(request.Term) || request.Term.Length > SearchLimits.MaxTermLength || request.Tables.Count == 0)
        {
            return Error.Validation("search.term_invalid", "Write the text to look for and choose the tables.");
        }

        return await SearchSession.RunAsync<DataSearchDto>(
            sessions,
            profiles,
            request.SessionId,
            async (handle, token) =>
            {
                if (!handle.Capabilities.GetState(CapabilityKeys.DataBrowse).IsUsable())
                {
                    return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataBrowse);
                }

                return await RunAsync(handle, request, progress, found, token);
            },
            cancellationToken);
    }

    private async Task<DataSearchDto> RunAsync(
        SessionHandle handle,
        DataSearchRequest request,
        IProgress<OperationProgress>? progress,
        IProgress<IReadOnlyList<DataFindingDto>>? found,
        CancellationToken cancellationToken)
    {
        var findings = new List<DataFindingDto>();
        var notSearched = new List<NotSearchedDto>();
        var searched = 0;
        var cancelled = false;
        for (var i = 0; i < request.Tables.Count; i++)
        {
            var table = request.Tables[i];
            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                notSearched.Add(new NotSearchedDto(table.Display, NotSearchedReason.Cancelled));
                continue;
            }

            if (findings.Count >= SearchLimits.MaxTotal)
            {
                notSearched.Add(new NotSearchedDto(table.Display, NotSearchedReason.TotalLimit));
                continue;
            }

            progress?.Report(new OperationProgress(table.Display, i, request.Tables.Count, null));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(SearchLimits.TableTimeoutSeconds), timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            Result<TableFindings> result;
            try
            {
                result = await SearchTableAsync(handle, table, request, SearchLimits.MaxTotal - findings.Count, linked.Token);
            }
            catch (OperationCanceledException)
            {
                result = Result<TableFindings>.Cancelled();
            }

            if (result.IsFailure)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    notSearched.Add(new NotSearchedDto(table.Display, NotSearchedReason.Cancelled));
                }
                else
                {
                    notSearched.Add(timeout.IsCancellationRequested || result.Error?.Category == ErrorCategory.Timeout
                        ? new NotSearchedDto(table.Display, NotSearchedReason.Timeout)
                        : new NotSearchedDto(table.Display, NotSearchedReason.Failed, result.Error?.Message));
                }

                continue;
            }

            searched++;
            if (result.Value.Cut)
            {
                notSearched.Add(new NotSearchedDto(table.Display, NotSearchedReason.Cut));
            }

            if (result.Value.ColumnsLeftOut)
            {
                notSearched.Add(new NotSearchedDto(table.Display, NotSearchedReason.TooManyColumns));
            }

            if (result.Value.Findings.Count > 0)
            {
                findings.AddRange(result.Value.Findings);
                found?.Report(result.Value.Findings);
            }
        }

        progress?.Report(new OperationProgress(string.Empty, request.Tables.Count, request.Tables.Count, null));
        return new DataSearchDto(findings, notSearched, searched, cancelled);
    }

    private sealed record TableFindings(IReadOnlyList<DataFindingDto> Findings, bool Cut, bool ColumnsLeftOut);

    private async Task<Result<TableFindings>> SearchTableAsync(
        SessionHandle handle, SearchTableDto table, DataSearchRequest request, int room, CancellationToken cancellationToken)
    {
        var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, table.ObjectId, null, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Result<TableFindings>.Cancelled() : loaded.Error!;
        }

        var columns = loaded.Value;
        var chosen = columns.Where(c => IsSearched(c, request)).Select(c => c.Name).ToList();
        if (chosen.Count == 0)
        {
            return new TableFindings([], false, false);
        }

        var leftOut = chosen.Count > SearchLimits.MaxColumns;
        if (leftOut)
        {
            chosen = chosen[..SearchLimits.MaxColumns];
        }

        var keys = columns.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToList();
        if (keys.Count == 0 && columns.Any(c => c.Name == "_id"))
        {
            keys = ["_id"];
        }

        var limit = Math.Min(SearchLimits.MaxPerTable, room);
        var built = handle.Connector.DataBrowser.BuildSearchCommand(new DataSearchQuery(
            table.ObjectId,
            [.. columns.Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey, c.Kind))],
            keys,
            chosen,
            request.Term,
            limit));
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var command = built.Value with { TimeoutSeconds = SearchLimits.TableTimeoutSeconds };
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return new Error("search.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        if (executed.IsFailure)
        {
            return executed.IsCancelled ? Result<TableFindings>.Cancelled() : executed.Error!;
        }

        if (executed.Value.ResultSets.FirstOrDefault() is not { } set)
        {
            return new TableFindings([], false, leftOut);
        }

        var names = set.Columns.Select(c => c.Name).ToList();
        var findings = new List<DataFindingDto>();
        var rows = 0;
        var cut = false;
        await foreach (var row in set.Rows.WithCancellation(cancellationToken))
        {
            if (++rows > limit)
            {
                cut = true;
                break;
            }

            var key = string.Join(", ", keys.Select(k => (Name: k, Index: names.IndexOf(k)))
                .Where(k => k.Index >= 0)
                .Select(k => k.Name + "=" + Shorten(Text(row[k.Index]), KeyValueLength)));
            for (var i = 0; i < chosen.Count; i++)
            {
                var index = names.IndexOf(chosen[i]);
                if (index < 0 || !Matches(row, names, i, index, request.Term))
                {
                    continue;
                }

                if (findings.Count == limit)
                {
                    cut = true;
                    break;
                }

                var value = Text(row[index]);
                findings.Add(new DataFindingDto(table, chosen[i], key, Snippet(value, request.Term), AsWritten(value, request.Term)));
            }
        }

        return new TableFindings(findings, cut, leftOut);
    }

    private static bool Matches(IReadOnlyList<object?> row, List<string> names, int searched, int index, string term)
    {
        var flag = names.IndexOf(FlagPrefix + searched.ToString(CultureInfo.InvariantCulture));
        return flag >= 0
            ? row[flag] is not (null or DBNull) && Convert.ToInt32(row[flag], CultureInfo.InvariantCulture) != 0
            : Text(row[index]).Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Text columns always; numbers, dates and UUIDs only when asked, and binary never.</summary>
    internal static bool IsSearched(BrowseColumnDto column, DataSearchRequest request)
    {
        var type = (column.DataType ?? string.Empty).ToUpperInvariant();

        // Arrays and structures of the server have CHAR in their name and no LIKE.
        if (type.Contains('[', StringComparison.Ordinal) || type.StartsWith("STRUCT", StringComparison.Ordinal)
            || type.StartsWith("MAP", StringComparison.Ordinal) || type.StartsWith("UNION", StringComparison.Ordinal))
        {
            return false;
        }

        return column.Kind switch
        {
            BrowseValueKind.Text => true,
            BrowseValueKind.Integer or BrowseValueKind.Decimal => request.Numbers,
            BrowseValueKind.DateTime => request.Dates,
            BrowseValueKind.Other => request.Identifiers
                && (type.Contains("UUID", StringComparison.Ordinal) || type.Contains("UNIQUEIDENTIFIER", StringComparison.Ordinal)),
            _ => false,
        };
    }

    private static string Text(object? value) => value switch
    {
        null or DBNull or byte[] => string.Empty,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private static string Shorten(string value, int length) => value.Length <= length ? value : value[..length] + "…";

    /// <summary>The part of the value that matched the term, with its own case and accents; the term when it is not found.</summary>
    internal static string AsWritten(string value, string term)
    {
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var at = compare.IndexOf(value.AsSpan(), term, CompareOptions.IgnoreCase, out var length);
        if (at < 0)
        {
            at = compare.IndexOf(value.AsSpan(), term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out length);
        }

        return at < 0 ? term : value.Substring(at, length);
    }

    /// <summary>The part of the value around the term, on one line.</summary>
    internal static string Snippet(string value, string term)
    {
        var at = CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
        var start = Math.Max(0, at - SnippetLead);
        var length = Math.Min(SnippetLength, value.Length - start);
        var text = new StringBuilder(length + 2);
        if (start > 0)
        {
            text.Append('…');
        }

        foreach (var ch in value.AsSpan(start, length))
        {
            text.Append(char.IsControl(ch) ? ' ' : ch);
        }

        if (start + length < value.Length)
        {
            text.Append('…');
        }

        return text.ToString();
    }

    private static async Task<Dictionary<(string Schema, string Table), long>> EstimateAsync(SessionHandle handle, CancellationToken cancellationToken)
    {
        var estimates = new Dictionary<(string, string), long>();
        if (handle.Connector.ObjectSearch?.BuildRowEstimate() is not { } command)
        {
            return estimates;
        }

        // Only for the warning: a server that refuses it gives no estimate.
        var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        if (executed.IsSuccess && executed.Value.ResultSets.FirstOrDefault() is { } set)
        {
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                if (row[1] is string name && row[2] is not (null or DBNull))
                {
                    estimates[(row[0] as string ?? string.Empty, name.TrimEnd())] = Convert.ToInt64(row[2], CultureInfo.InvariantCulture);
                }
            }
        }

        return estimates;
    }
}
