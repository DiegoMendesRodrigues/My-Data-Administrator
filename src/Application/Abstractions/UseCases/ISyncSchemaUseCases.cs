using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Shows what synchronizing a database with a desired structure would run, without running it (RF-MDA-043).</summary>
public interface IPreviewSyncUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<SyncPreviewDto>> ExecuteAsync(SyncRequest request, CancellationToken cancellationToken);
}

/// <summary>Runs a synchronization the user confirmed (RF-MDA-043, ADR-MDA-026).</summary>
public interface IExecuteSyncUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<SyncResultDto>> ExecuteAsync(SyncRequest request, CancellationToken cancellationToken);
}

/// <summary>The history of the synchronizations that ran (ADR-MDA-026).</summary>
public interface IMigrationHistoryUseCases
{
    /// <summary>Lists runs, newest first; a null connection lists every connection.</summary>
    Task<Result<IReadOnlyList<MigrationRunDto>>> ListAsync(Guid? connectionId, int take, CancellationToken cancellationToken);

    /// <summary>Applies the retention. Returns how many runs were removed.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}
