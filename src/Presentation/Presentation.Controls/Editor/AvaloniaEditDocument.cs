using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// <see cref="IEditorDocument"/> over the AvaloniaEdit <see cref="TextDocument"/>, which is the .NET
/// mirror of the text that ADR-MDA-001 requires. The caret and the selection live in the text area, not
/// in the document, so the adapter remembers the last values while no editor is attached.
/// </summary>
public sealed class AvaloniaEditDocument : IEditorDocument
{
    private TextArea? _area;
    private int _caret;
    private EditorSelection _selection;

    /// <summary>Creates an empty document.</summary>
    public AvaloniaEditDocument()
    {
        Document = new TextDocument();
        Document.Changed += OnDocumentChanged;
    }

    /// <inheritdoc />
    public event EventHandler<EditorDocumentChangedEventArgs>? Changed;

    /// <summary>The underlying AvaloniaEdit document.</summary>
    public TextDocument Document { get; }

    /// <inheritdoc />
    public int Length => Document.TextLength;

    /// <inheritdoc />
    public int Version { get; private set; }

    /// <inheritdoc />
    public int CaretOffset => _area is { } area ? area.Caret.Offset : _caret;

    /// <inheritdoc />
    public EditorSelection Selection => _area is { } area ? ReadSelection(area) : _selection;

    /// <inheritdoc />
    public string GetText() => Document.Text;

    /// <inheritdoc />
    public string GetText(int offset, int length) => Document.GetText(offset, length);

    /// <inheritdoc />
    public void Replace(int offset, int length, string text) => Document.Replace(offset, length, text);

    /// <inheritdoc />
    public void SetText(string text) => Document.Replace(0, Document.TextLength, text);

    /// <inheritdoc />
    public IEditorSnapshot CreateSnapshot() => new Snapshot(Document.CreateSnapshot().Text);

    /// <summary>Remembers the editor that shows this document, to read its caret and selection.</summary>
    internal void Attach(TextArea area) => _area = area;

    /// <summary>Forgets the editor, keeping the last caret and selection.</summary>
    internal void Detach(TextArea area)
    {
        if (!ReferenceEquals(_area, area))
        {
            return;
        }

        _caret = area.Caret.Offset;
        _selection = ReadSelection(area);
        _area = null;
    }

    private static EditorSelection ReadSelection(TextArea area) =>
        area.Selection.IsEmpty ? new EditorSelection(area.Caret.Offset, 0) : new EditorSelection(area.Selection.SurroundingSegment.Offset, area.Selection.Length);

    private void OnDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        Version++;
        Changed?.Invoke(this, new EditorDocumentChangedEventArgs(e.Offset, e.RemovalLength, e.InsertionLength));
    }

    private sealed record Snapshot(string Text) : IEditorSnapshot
    {
        public int Length => Text.Length;
    }
}

/// <summary>Creates <see cref="AvaloniaEditDocument"/> documents.</summary>
public sealed class AvaloniaEditDocumentFactory : IEditorDocumentFactory
{
    /// <inheritdoc />
    public IEditorDocument Create() => new AvaloniaEditDocument();
}
