using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads and maintains the local audit trail (RN-MDA-009, ADR-MDA-016).</summary>
public interface IAuditUseCases
{
    /// <summary>Applies the retention settings. Returns how many events were removed.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);

    /// <summary>Lists events, newest first.</summary>
    Task<Result<IReadOnlyList<AuditEventDto>>> ListAsync(AuditFilter filter, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Counts the events that match the filter.</summary>
    Task<Result<int>> CountAsync(AuditFilter filter, CancellationToken cancellationToken);

    /// <summary>Deletes every event, or only those of one connection. Returns how many were removed.</summary>
    Task<Result<int>> ClearAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Gets the switch and the retention.</summary>
    Task<Result<AuditSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Changes the switch and the retention, then applies the retention.</summary>
    Task<Result<Unit>> SaveSettingsAsync(AuditSettingsDto settings, CancellationToken cancellationToken);
}
