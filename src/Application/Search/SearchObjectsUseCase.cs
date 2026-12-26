using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Search;

/// <summary>
/// Search of objects in the whole database (RF-MDA-016, ADR-MDA-074). Reads only: every command is checked by the classifier.
/// The term is never logged, audited or stored.
/// </summary>
internal sealed class SearchObjectsUseCase(
    ISessionManager sessions,
    IConnectionProfileRepository profiles,
    IStatementClassifier classifier,
    TimeProvider timeProvider) : ISearchObjectsUseCase
{
    public async Task<Result<ObjectSearchDto>> ExecuteAsync(ObjectSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var term = request.Term?.Trim() ?? string.Empty;
        if (term.Length is 0 or > SearchLimits.MaxTermLength || request.Kinds.Count == 0)
        {
            return Error.Validation("search.term_invalid", "Write the text to look for and choose what to look in.");
        }

        return await SearchSession.RunAsync(
            sessions,
            profiles,
            request.SessionId,
            (handle, token) => RunAsync(handle, request with { Term = term }, token),
            cancellationToken);
    }

    private async Task<Result<ObjectSearchDto>> RunAsync(SessionHandle handle, ObjectSearchRequest request, CancellationToken cancellationToken)
    {
        if (handle.Connector.ObjectSearch is not { } provider)
        {
            return Error.Unsupported("search.unsupported", "This connector cannot search objects.");
        }

        var found = new List<FoundObject>();
        var notSearched = new List<NotSearchedDto>();
        var cancelled = false;
        foreach (var step in provider.BuildSteps(new ObjectSearchQuery(request.Term, request.Kinds, request.Definitions)))
        {
            var name = step.Kind.ToString();
            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                notSearched.Add(new NotSearchedDto(name, NotSearchedReason.Cancelled));
                continue;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(SearchLimits.TableTimeoutSeconds), timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            Result<IReadOnlyList<FoundObject>> result;
            try
            {
                result = step.Command is { } command
                    ? await ReadAsync(handle, step.Kind, command, linked.Token)
                    : await step.Read!(handle.Session, linked.Token);
            }
            catch (OperationCanceledException)
            {
                result = Result<IReadOnlyList<FoundObject>>.Cancelled();
            }

            if (result.IsFailure)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    notSearched.Add(new NotSearchedDto(name, NotSearchedReason.Cancelled));
                }
                else
                {
                    notSearched.Add(timeout.IsCancellationRequested || result.Error?.Category == ErrorCategory.Timeout
                        ? new NotSearchedDto(name, NotSearchedReason.Timeout)
                        : new NotSearchedDto(name, NotSearchedReason.Failed, result.Error?.Message));
                }

                continue;
            }

            var room = SearchLimits.MaxObjects - found.Count;
            if (result.Value.Count > room)
            {
                notSearched.Add(new NotSearchedDto(name, NotSearchedReason.Cut));
            }

            found.AddRange(result.Value.Take(Math.Max(0, room)));
        }

        return new ObjectSearchDto(found, notSearched, cancelled);
    }

    private async Task<Result<IReadOnlyList<FoundObject>>> ReadAsync(
        SessionHandle handle, FoundObjectKind kind, DatabaseCommand command, CancellationToken cancellationToken)
    {
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return new Error("search.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var executed = await handle.Connector.QueryExecutor.ExecuteAsync(
            handle.Session, command with { TimeoutSeconds = SearchLimits.TableTimeoutSeconds }, null, cancellationToken);
        if (executed.IsFailure)
        {
            return executed.IsCancelled ? Result<IReadOnlyList<FoundObject>>.Cancelled() : executed.Error!;
        }

        var objects = new List<FoundObject>();
        if (executed.Value.ResultSets.FirstOrDefault() is { } set)
        {
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                objects.Add(new FoundObject(kind, Text(row[0]), Text(row[1]), Text(row[2]) ?? string.Empty,
                    Convert.ToInt32(row[3], CultureInfo.InvariantCulture) != 0));
                if (objects.Count > SearchLimits.MaxObjects)
                {
                    break;
                }
            }
        }

        return Result<IReadOnlyList<FoundObject>>.Success(objects);
    }

    private static string? Text(object? value) =>
        value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture)?.TrimEnd();
}
