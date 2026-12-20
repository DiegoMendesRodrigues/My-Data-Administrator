using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Editor;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Editor;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.Editor;

/// <summary>
/// Editor tabs that survive closing a session. They follow the history mode (ADR-MDA-006): only <c>Full</c> keeps
/// text; a text that may hold credentials, or that is over 1 MiB, is not kept (the tab is simply not restored).
/// </summary>
internal sealed class EditorDraftUseCases(
    IEditorDraftRepository drafts,
    QueryHistorySettingsStore settingsStore,
    ISqlCredentialDetector credentialDetector,
    TimeProvider timeProvider) : IEditorDraftUseCases
{
    /// <summary>Largest text kept per draft (UTF-16 characters).</summary>
    internal const int MaxTextLength = 1024 * 1024;

    public async Task<Result<IReadOnlyList<EditorDraftDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var settings = await settingsStore.LoadAsync(cancellationToken);
        if (settings.Mode != QueryHistoryMode.Full)
        {
            return Array.Empty<EditorDraftDto>();
        }

        var listed = await drafts.ListAsync(new ConnectionId(connectionId), cancellationToken);
        return listed.IsFailure
            ? listed.Error
            : listed.Value.Select(d => new EditorDraftDto(d.Id, d.Title, d.FilePath, d.SqlText, d.CaretOffset)).ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(
        Guid connectionId, string connectorId, IReadOnlyList<EditorDraftDto> tabs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var id = new ConnectionId(connectionId);
        var settings = await settingsStore.LoadAsync(cancellationToken);
        if (settings.Mode != QueryHistoryMode.Full)
        {
            return await drafts.ReplaceAsync(id, [], cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        var kept = new List<EditorDraft>(tabs.Count);
        foreach (var tab in tabs)
        {
            if (tab.FilePath is { Length: > 0 } path)
            {
                kept.Add(new EditorDraft(tab.Id, id, connectorId, tab.Title, path, null, 0, kept.Count, now));
            }
            else if (!string.IsNullOrEmpty(tab.SqlText)
                && tab.SqlText.Length <= MaxTextLength
                && !credentialDetector.MayContainCredentials(tab.SqlText))
            {
                kept.Add(new EditorDraft(
                    tab.Id, id, connectorId, tab.Title, null, tab.SqlText, Math.Clamp(tab.CaretOffset, 0, tab.SqlText.Length), kept.Count, now));
            }
        }

        return await drafts.ReplaceAsync(id, kept, cancellationToken);
    }
}
