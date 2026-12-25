using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Editor;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of the editor tabs of each connection (RF-MDA-025).</summary>
public interface IEditorDraftRepository
{
    /// <summary>Lists the drafts of a connection, in tab order.</summary>
    Task<Result<IReadOnlyList<EditorDraft>>> ListAsync(ConnectionId connectionId, string? database, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the stored drafts of the connection, in that database, exactly <paramref name="drafts"/>, in one transaction: new
    /// ones are added, known ones updated, the others removed.
    /// </summary>
    Task<Result<Unit>> ReplaceAsync(
        ConnectionId connectionId, string? database, IReadOnlyList<EditorDraft> drafts, CancellationToken cancellationToken);
}
