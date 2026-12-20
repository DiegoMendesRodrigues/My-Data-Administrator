using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Editor;

/// <summary>
/// An editor tab kept so it comes back when the connection is opened again (RF-MDA-025, ADR-MDA-006).
/// A tab linked to a file keeps only the path; an untitled one keeps its text.
/// </summary>
/// <param name="Id">Draft identifier.</param>
/// <param name="ConnectionId">The connection the tab belongs to.</param>
/// <param name="ConnectorId">Connector of the connection.</param>
/// <param name="Title">Name of the tab when it has no file.</param>
/// <param name="FilePath">The file the tab is linked to, if any.</param>
/// <param name="SqlText">The text of an untitled tab; <c>null</c> when the tab is linked to a file.</param>
/// <param name="CaretOffset">Caret position.</param>
/// <param name="Order">Position among the tabs of the connection.</param>
/// <param name="UpdatedAtUtc">When it was last saved.</param>
public sealed record EditorDraft(
    Guid Id,
    ConnectionId ConnectionId,
    string ConnectorId,
    string Title,
    string? FilePath,
    string? SqlText,
    int CaretOffset,
    int Order,
    DateTimeOffset UpdatedAtUtc);
