namespace MyDataAdministrator.Presentation.ViewModels.Editor;

/// <summary>A selected range of the document (<see cref="Length"/> zero means no selection).</summary>
/// <param name="Start">Offset of the first selected character.</param>
/// <param name="Length">Number of selected characters.</param>
public readonly record struct EditorSelection(int Start, int Length)
{
    /// <summary>Whether any text is selected.</summary>
    public bool IsEmpty => Length == 0;
}

/// <summary>Describes one change to an <see cref="IEditorDocument"/>; carries no text, so a change costs nothing.</summary>
/// <param name="Offset">Offset where the change happened.</param>
/// <param name="RemovedLength">Number of characters removed.</param>
/// <param name="InsertedLength">Number of characters inserted.</param>
public sealed record EditorDocumentChangedEventArgs(int Offset, int RemovedLength, int InsertedLength);

/// <summary>Immutable copy of the document, safe to read outside the UI thread (autosave, Sprint 14).</summary>
public interface IEditorSnapshot
{
    /// <summary>Number of characters.</summary>
    int Length { get; }

    /// <summary>The whole text.</summary>
    string Text { get; }
}

/// <summary>
/// The SQL text as view models see it, without knowing the editor component (ADR-MDA-001): the control
/// can be swapped without losing the document (RNF-MDA-005). There is deliberately no <c>string</c>
/// property bound to each key stroke: a 20 MB document would turn that into garbage and stalls.
/// </summary>
public interface IEditorDocument
{
    /// <summary>Raised after every change, on the UI thread.</summary>
    event EventHandler<EditorDocumentChangedEventArgs>? Changed;

    /// <summary>Number of characters.</summary>
    int Length { get; }

    /// <summary>Counter that grows with every change.</summary>
    int Version { get; }

    /// <summary>Caret offset (the last known one while no editor is attached).</summary>
    int CaretOffset { get; }

    /// <summary>The current selection (the last known one while no editor is attached).</summary>
    EditorSelection Selection { get; }

    /// <summary>Copies the whole text.</summary>
    string GetText();

    /// <summary>Copies a range of the text.</summary>
    string GetText(int offset, int length);

    /// <summary>Replaces a range; the change can be undone.</summary>
    void Replace(int offset, int length, string text);

    /// <summary>Replaces the whole text; the change can be undone.</summary>
    void SetText(string text);

    /// <summary>Takes an immutable copy of the text.</summary>
    IEditorSnapshot CreateSnapshot();
}

/// <summary>Creates documents, so view models do not depend on the editor component.</summary>
public interface IEditorDocumentFactory
{
    /// <summary>Creates an empty document.</summary>
    IEditorDocument Create();
}
