using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Schema;

/// <summary>Lists the history of synchronizations and applies its retention (ADR-MDA-026).</summary>
internal sealed class MigrationHistoryUseCases(IMigrationHistoryRepository history, TimeProvider timeProvider) : IMigrationHistoryUseCases
{
    public async Task<Result<IReadOnlyList<MigrationRunDto>>> ListAsync(Guid? connectionId, int take, CancellationToken cancellationToken)
    {
        var runs = await history.ListAsync(connectionId is { } id ? new ConnectionId(id) : null, Math.Clamp(take, 1, MigrationRecorder.MaxEntries), cancellationToken);
        return runs.IsFailure
            ? runs.Error!
            : runs.Value.Select(r => new MigrationRunDto(r.Id, r.ConnectionId?.Value, r.StartedAtUtc, r.Status, r.StepsTotal, r.StepsApplied, r.Destructive, r.ErrorCode)).ToArray();
    }

    public Task<Result<int>> PurgeAsync(CancellationToken cancellationToken) =>
        history.PurgeAsync(timeProvider.GetUtcNow() - MigrationRecorder.Retention, MigrationRecorder.MaxEntries, cancellationToken);
}
