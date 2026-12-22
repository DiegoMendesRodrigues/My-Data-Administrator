namespace MyDataAdministrator.Application.Contracts.Editor;

/// <summary>An editor tab as the application stores it.</summary>
/// <param name="Id">Draft identifier, stable while the tab lives.</param>
/// <param name="Title">Name of the tab when it has no file.</param>
/// <param name="FilePath">The file the tab is linked to, if any; then no text is kept.</param>
/// <param name="SqlText">The text of an untitled tab.</param>
/// <param name="CaretOffset">Caret position.</param>
public sealed record EditorDraftDto(Guid Id, string Title, string? FilePath, string? SqlText, int CaretOffset)
{
    /// <summary>Largest text kept per draft (UTF-16 characters); a longer one is not kept.</summary>
    public const int MaxTextLength = 1024 * 1024;
}
