using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads and manages the local SQL history (RF-MDA-025, ADR-MDA-006).</summary>
public interface IQueryHistoryUseCases
{
    /// <summary>Lists entries, newest first; <paramref name="connectionId"/> null lists every connection.</summary>
    Task<Result<IReadOnlyList<QueryHistoryEntryDto>>> ListAsync(
        Guid? connectionId, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Counts the entries; <paramref name="connectionId"/> null counts every connection.</summary>
    Task<Result<int>> CountAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Deletes one entry.</summary>
    Task<Result<Unit>> DeleteEntryAsync(Guid entryId, CancellationToken cancellationToken);

    /// <summary>Deletes every entry, or only those of one connection. Returns how many were removed.</summary>
    Task<Result<int>> ClearAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Gets the current mode and retention.</summary>
    Task<Result<QueryHistorySettingsDto>> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Changes the mode and retention, then applies the new retention.</summary>
    Task<Result<Unit>> SaveSettingsAsync(QueryHistorySettingsDto settings, CancellationToken cancellationToken);

    /// <summary>Applies the retention now. Returns how many entries were removed.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}
