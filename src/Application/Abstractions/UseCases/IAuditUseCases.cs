using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Maintenance of the local audit trail (ADR-MDA-016).</summary>
public interface IAuditUseCases
{
    /// <summary>Applies the retention settings. Returns how many events were removed.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}
