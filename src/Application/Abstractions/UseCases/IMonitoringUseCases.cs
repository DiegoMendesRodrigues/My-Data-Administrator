using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Sessions and locks of the server, and ending a session (RF-MDA-050, ADR-MDA-042).</summary>
public interface IMonitoringUseCases
{
    /// <summary>Lists the open sessions; unsupported when the connector has no such view.</summary>
    Task<Result<SessionsSnapshotDto>> ListSessionsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Lists the waits caused by another session.</summary>
    Task<Result<LocksSnapshotDto>> ListLocksAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a session. Always asks for confirmation (the token is tied to the command), refuses the session that is looking and
    /// read-only profiles, and audits <c>monitor.kill_session</c> without text.
    /// </summary>
    Task<Result<KillSessionResultDto>> KillSessionAsync(KillSessionRequest request, CancellationToken cancellationToken);
}
