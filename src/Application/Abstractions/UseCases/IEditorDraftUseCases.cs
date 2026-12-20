using MyDataAdministrator.Application.Contracts.Editor;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Keeps and restores the editor tabs of a connection (RF-MDA-025, ADR-MDA-006).</summary>
public interface IEditorDraftUseCases
{
    /// <summary>The saved tabs of a connection, in order.</summary>
    Task<Result<IReadOnlyList<EditorDraftDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the tabs a connection has now, replacing what was saved. Texts are kept only in the history mode
    /// <c>Full</c> and never when they may carry credentials or exceed 1 MiB; in any other mode the saved
    /// drafts of the connection are removed.
    /// </summary>
    Task<Result<Unit>> SaveAsync(Guid connectionId, string connectorId, IReadOnlyList<EditorDraftDto> tabs, CancellationToken cancellationToken);
}
