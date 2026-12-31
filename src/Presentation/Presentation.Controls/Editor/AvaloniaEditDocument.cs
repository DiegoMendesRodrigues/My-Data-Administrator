using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// <see cref="IEditorDocument"/> over the AvaloniaEdit <see cref="TextDocument"/>, which is the .NET
/// mirror of the text that ADR-MDA-001 requires. The caret and the selection live in the text area, not
/// in the document, so the adapter remembers the last values while no editor is attached.
/// </summary>
public sealed class AvaloniaEditDocument : IBookmarkableDocument
{
    private readonly List<(TextAnchor Anchor, string Label, bool Approximate)> _marks = [];
    private TextArea? _area;
    private bool _reveal;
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

    /// <summary>Asked of the lines the document already keeps: the status bar wants it after every key, and the text is not copied.</summary>
    public (int Line, int Column) PlaceOf(int offset)
    {
        var line = Document.GetLineByOffset(offset);
        return (line.LineNumber, offset - line.Offset + 1);
    }

    /// <inheritdoc />
    public void Replace(int offset, int length, string text) => Document.Replace(offset, length, text);

    /// <inheritdoc />
    public void SetText(string text) => Document.Replace(0, Document.TextLength, text);

    /// <summary>Remembers the editor that shows this document, to read its caret and selection.</summary>
    internal void Attach(TextArea area)
    {
        _area = area;
        if (_reveal)
        {
            // A line asked for before the editor existed.
            _reveal = false;
            area.Caret.Offset = Math.Min(_caret, Document.TextLength);
            Avalonia.Threading.Dispatcher.UIThread.Post(area.Caret.BringCaretToView);
        }
    }

    /// <inheritdoc />
    public event EventHandler? MarksChanged;

    /// <inheritdoc />
    public bool MarksEnabled { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<LineMark> Marks =>
        [.. _marks.Where(m => !m.Anchor.IsDeleted).Select(m => new LineMark(m.Anchor.Line, m.Label, m.Approximate)).DistinctBy(m => m.Line).OrderBy(m => m.Line)];

    /// <inheritdoc />
    public int LineCount => Document.LineCount;

    /// <inheritdoc />
    public int CaretLine => Document.GetLineByOffset(Math.Min(CaretOffset, Document.TextLength)).LineNumber;

    /// <inheritdoc />
    public string LineText(int line) => Document.GetText(Document.GetLineByNumber(line));

    /// <inheritdoc />
    public void LoadMarks(IEnumerable<LineMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        _marks.Clear();
        foreach (var mark in marks.Where(m => m.Line >= 1 && m.Line <= Document.LineCount))
        {
            _marks.Add((Anchor(mark.Line), mark.Label, mark.Approximate));
        }

        MarksEnabled = true;
        MarksChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public bool ToggleMark(int line)
    {
        line = Math.Clamp(line, 1, Document.LineCount);
        _marks.RemoveAll(m => m.Anchor.IsDeleted);
        if (_marks.RemoveAll(m => m.Anchor.Line == line) == 0)
        {
            if (_marks.Count >= Application.Contracts.Projects.BookmarkLines.MaxPerFile)
            {
                return false;
            }

            _marks.Add((Anchor(line), string.Empty, false));
        }

        MarksChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc />
    public void RenameMark(int line, string label)
    {
        var index = _marks.FindIndex(m => !m.Anchor.IsDeleted && m.Anchor.Line == line);
        if (index >= 0)
        {
            _marks[index] = (_marks[index].Anchor, label, _marks[index].Approximate);
            MarksChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public void GoToLine(int line)
    {
        var offset = Document.GetLineByNumber(Math.Clamp(line, 1, Document.LineCount)).Offset;
        if (_area is { } area)
        {
            area.Caret.Offset = offset;
            area.Caret.BringCaretToView();
        }
        else
        {
            (_caret, _selection, _reveal) = (offset, new EditorSelection(offset, 0), true);
        }
    }

    private TextAnchor Anchor(int line)
    {
        var anchor = Document.CreateAnchor(Document.GetLineByNumber(line).Offset);
        anchor.MovementType = AnchorMovementType.AfterInsertion;
        anchor.SurviveDeletion = true;
        return anchor;
    }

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
        Changed?.Invoke(this, new EditorDocumentChangedEventArgs(e.Offset, e.InsertionLength));
    }
}

/// <summary>Creates <see cref="AvaloniaEditDocument"/> documents.</summary>
public sealed class AvaloniaEditDocumentFactory : IEditorDocumentFactory
{
    /// <inheritdoc />
    public IEditorDocument Create() => new AvaloniaEditDocument();
}
