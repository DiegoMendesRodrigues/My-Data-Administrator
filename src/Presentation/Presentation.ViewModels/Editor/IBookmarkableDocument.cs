namespace MyDataAdministrator.Presentation.ViewModels.Editor;

/// <summary>A marked line of a document.</summary>
/// <param name="Line">The line, from 1; it follows the text as it is edited.</param>
/// <param name="Label">Name given by the user, or empty.</param>
/// <param name="Approximate">Whether the marked text was not found where it was left.</param>
public sealed record LineMark(int Line, string Label, bool Approximate = false);

/// <summary>A document whose lines can be marked (ADR-MDA-085, RF-MDA-027).</summary>
public interface IBookmarkableDocument : IEditorDocument
{
    /// <summary>Raised when a mark is added, removed or renamed, and when marks are switched on.</summary>
    event EventHandler? MarksChanged;

    /// <summary>Whether marks are kept for this document: it is a file of a project.</summary>
    bool MarksEnabled { get; }

    /// <summary>The marked lines, in order.</summary>
    IReadOnlyList<LineMark> Marks { get; }

    /// <summary>Number of lines.</summary>
    int LineCount { get; }

    /// <summary>Line of the caret, from 1.</summary>
    int CaretLine { get; }

    /// <summary>The text of a line, without its line break.</summary>
    string LineText(int line);

    /// <summary>Switches marks on, with the ones that were stored.</summary>
    void LoadMarks(IEnumerable<LineMark> marks);

    /// <summary>Marks the line, or removes its mark; false when the file already has the most marks.</summary>
    bool ToggleMark(int line);

    /// <summary>Names the mark of a line.</summary>
    void RenameMark(int line, string label);

    /// <summary>Puts the caret at the start of a line, also before an editor shows the document.</summary>
    void GoToLine(int line);
}
