using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Search;

/// <summary>
/// The session a search runs on (ADR-MDA-074): one of its own in the same database, so that the editor is not held, closed at
/// the end. A database in memory exists only in its session, so there the current one is used.
/// </summary>
internal static class SearchSession
{
    private const string InMemory = ":memory:";

    public static async Task<Result<T>> RunAsync<T>(
        ISessionManager sessions,
        IConnectionProfileRepository profiles,
        Guid sessionId,
        Func<SessionHandle, CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var current))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var profile = await profiles.GetAsync(current.Context.ConnectionId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error!;
        }

        var handle = current;
        var owned = false;
        if (profile.Value.Endpoint.Trim() != InMemory)
        {
            var opened = await sessions.OpenAsync(current.Context.ConnectionId, current.Session.Descriptor.Database, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.IsCancelled ? Result<T>.Cancelled() : opened.Error!;
            }

            handle = opened.Value;
            owned = true;
        }

        try
        {
            if (!handle.Lifetime.TryBeginOperation(out var operation))
            {
                return ApplicationErrors.SessionNotFound;
            }

            using (operation)
            {
                // Closing the session the search came from (its workspace) stops it too.
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken, handle.Lifetime.Closing, current.Lifetime.Closing);
                return await work(handle, linked.Token);
            }
        }
        finally
        {
            if (owned)
            {
                await sessions.CloseAsync(handle.Session.Descriptor.SessionId, CancellationToken.None);
            }
        }
    }
}
