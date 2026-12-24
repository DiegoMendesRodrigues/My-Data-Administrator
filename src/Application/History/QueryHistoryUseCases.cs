using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.History;

/// <summary>Lists, deletes and configures the local SQL history (RF-MDA-025, ADR-MDA-006).</summary>
internal sealed class QueryHistoryUseCases(
    IQueryHistoryRepository history,
    QueryHistorySettingsStore settingsStore,
    QueryHistoryRecorder recorder) : IQueryHistoryUseCases
{
    private const int MaxPageSize = 500;

    public async Task<Result<IReadOnlyList<QueryHistoryEntryDto>>> ListAsync(
        Guid? connectionId, int skip, int take, CancellationToken cancellationToken)
    {
        if (skip < 0 || take < 1 || take > MaxPageSize)
        {
            return ApplicationErrors.PageSizeOutOfRange(MaxPageSize);
        }

        var listed = await history.ListAsync(
            connectionId is { } id ? new ConnectionId(id) : null, skip, take, cancellationToken);
        return listed.Map<IReadOnlyList<QueryHistoryEntryDto>>(entries => entries.Select(ToDto).ToArray());
    }

    public Task<Result<int>> CountAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        history.CountAsync(connectionId is { } id ? new ConnectionId(id) : null, cancellationToken);

    public Task<Result<Unit>> DeleteEntryAsync(Guid entryId, CancellationToken cancellationToken) =>
        entryId == Guid.Empty
            ? Task.FromResult<Result<Unit>>(ApplicationErrors.InvalidIdentifier("history entry"))
            : history.DeleteAsync(entryId, cancellationToken);

    public Task<Result<int>> ClearAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        history.ClearAsync(connectionId is { } id ? new ConnectionId(id) : null, cancellationToken);

    public async Task<Result<QueryHistorySettingsDto>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken);
        return new QueryHistorySettingsDto(settings.Mode.ToString(), settings.RetentionDays, settings.MaxEntries);
    }

    public async Task<Result<Unit>> SaveSettingsAsync(QueryHistorySettingsDto settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!Enum.TryParse<QueryHistoryMode>(settings.Mode, ignoreCase: false, out var mode))
        {
            return ApplicationErrors.HistoryModeInvalid(settings.Mode);
        }

        var parsed = new QueryHistorySettings(mode, settings.RetentionDays, settings.MaxEntries);
        if (!parsed.IsValid)
        {
            return ApplicationErrors.HistorySettingsOutOfRange;
        }

        var saved = await settingsStore.SaveAsync(parsed, cancellationToken);
        if (saved.IsFailure)
        {
            return saved;
        }

        await recorder.PurgeAsync(parsed);
        return Result.Success();
    }

    public async Task<Result<int>> PurgeAsync(CancellationToken cancellationToken) =>
        await recorder.PurgeAsync(await settingsStore.LoadAsync(cancellationToken));

    private static QueryHistoryEntryDto ToDto(QueryHistoryEntry e) => new(
        e.Id,
        e.ConnectionId?.Value,
        e.ConnectorId,
        e.SqlText,
        e.TextTruncated,
        e.StatementCount,
        e.Outcome.ToString(),
        e.DurationMilliseconds,
        e.RowsAffected,
        e.ErrorCode,
        e.ExecutedAtUtc);
}
