using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Sessions;

/// <summary>Opens a session through the session manager.</summary>
internal sealed class OpenSessionUseCase(ISessionManager sessions) : IOpenSessionUseCase
{
    public async Task<Result<SessionDescriptor>> ExecuteAsync(Guid connectionId, string? database, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var opened = await sessions.OpenAsync(new ConnectionId(connectionId), database, cancellationToken);
        return opened.Map(handle => handle.Session.Descriptor);
    }
}

/// <summary>Closes a session through the session manager.</summary>
internal sealed class CloseSessionUseCase(ISessionManager sessions) : ICloseSessionUseCase
{
    public Task<Result<Unit>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty)
        {
            return Task.FromResult(Result.Failure(ApplicationErrors.InvalidIdentifier("session")));
        }

        return sessions.CloseAsync(new SessionId(sessionId), cancellationToken);
    }
}
