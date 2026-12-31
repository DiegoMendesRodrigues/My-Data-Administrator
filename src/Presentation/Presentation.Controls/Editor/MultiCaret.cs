using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>One cursor: where its selection started and where the caret is (both the same when nothing is selected).</summary>
internal readonly record struct EditorCursor(int Anchor, int Caret)
{
    public int Start => Math.Min(Anchor, Caret);

    public int End => Math.Max(Anchor, Caret);

    public int Length => End - Start;
}

/// <summary>
/// Loose cursors over the AvaloniaEdit text area, which has only one (ADR-MDA-001 complement). The text area keeps the
/// main cursor; the others live here. While there is more than one, typing, deleting, moving and the clipboard act on all
/// of them and each edit is a single undo step. Anything else that changes the text or moves the main cursor goes back to
/// one cursor, so the extra positions can never point into text that moved under them.
/// </summary>
internal sealed class MultiCaret : IBackgroundRenderer
{
    /// <summary>Most cursors at once.</summary>
    public const int Limit = 500;

    private static readonly IBrush SelectionFill = new SolidColorBrush(Color.FromArgb(80, 0, 120, 215));
    private readonly TextArea _area;
    private readonly TextDocument _document;
    private readonly List<EditorCursor> _others = [];
    private bool _working;

    public MultiCaret(TextArea area)
    {
        _area = area;
        area.TextView.BackgroundRenderers.Add(this);
        area.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        area.Caret.PositionChanged += (_, _) => DropUnlessWorking();
        area.SelectionChanged += (_, _) => DropUnlessWorking();
        _document = area.Document;
        _document.Changed += OnDocumentChanged;
    }

    /// <summary>Lets go of the document, which outlives the editor: each time a tab is shown it gets a new one.</summary>
    public void Detach() => _document.Changed -= OnDocumentChanged;

    private void OnDocumentChanged(object? sender, DocumentChangeEventArgs e) => DropUnlessWorking();

    /// <summary>How many cursors there are.</summary>
    public int Count => _others.Count + 1;

    /// <summary>All cursors, the main one first.</summary>
    public IReadOnlyList<EditorCursor> Cursors => [Main, .. _others];

    KnownLayer IBackgroundRenderer.Layer => KnownLayer.Caret;

    private EditorCursor Main
    {
        get
        {
            var caret = _area.Caret.Offset;
            if (_area.Selection.IsEmpty)
            {
                return new EditorCursor(caret, caret);
            }

            var segment = _area.Selection.SurroundingSegment;
            return new EditorCursor(caret == segment.Offset ? segment.EndOffset : segment.Offset, caret);
        }
    }

    private TextDocument Document => _area.Document;

    private bool ReadOnly => !_area.ReadOnlySectionProvider.CanInsert(_area.Caret.Offset);

    /// <summary>Goes back to the main cursor alone.</summary>
    public void Clear()
    {
        if (_others.Count > 0)
        {
            _others.Clear();
            Redraw();
        }
    }

    /// <summary>Selects the word at the caret or, when something is selected, also its next occurrence.</summary>
    public void AddNextOccurrence()
    {
        var main = Main;
        if (main.Length == 0)
        {
            if (WordAt(main.Caret) is { } word)
            {
                Set([word]);
            }

            return;
        }

        if (Count >= Limit)
        {
            return;
        }

        var text = Document.Text;
        var sought = text.Substring(main.Start, main.Length);
        var taken = Cursors;
        var from = main.End;
        for (var turn = 0; turn < 2; turn++)
        {
            var at = text.IndexOf(sought, from, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                if (!taken.Any(c => c.Start < at + sought.Length && at < c.End))
                {
                    Set([new EditorCursor(at, at + sought.Length), .. taken]);
                    return;
                }

                at = text.IndexOf(sought, at + sought.Length, StringComparison.OrdinalIgnoreCase);
            }

            from = 0;
        }
    }

    /// <summary>A cursor on every occurrence of the selection, or of the word at the caret.</summary>
    public void SelectAllOccurrences()
    {
        var main = Main.Length > 0 ? Main : WordAt(Main.Caret) ?? default;
        if (main.Length == 0)
        {
            return;
        }

        var text = Document.Text;
        var sought = text.Substring(main.Start, main.Length);
        var found = new List<EditorCursor> { new(main.Start, main.End) };
        for (var at = text.IndexOf(sought, StringComparison.OrdinalIgnoreCase);
            at >= 0 && found.Count < Limit;
            at = text.IndexOf(sought, at + sought.Length, StringComparison.OrdinalIgnoreCase))
        {
            if (at + sought.Length <= main.Start || at >= main.End)
            {
                found.Add(new EditorCursor(at, at + sought.Length));
            }
        }

        Set(found);
    }

    /// <summary>Adds a cursor at a position and makes it the main one.</summary>
    public void Add(int offset)
    {
        if (Count < Limit)
        {
            Set([new EditorCursor(offset, offset), .. Cursors]);
        }
    }

    /// <summary>Writes the same text at every cursor, over its selection.</summary>
    public void Insert(string text) => Edit((cursor, _) => (cursor.Start, cursor.Length, text));

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (_others.Count == 0 || !textView.VisualLinesValid)
        {
            return;
        }

        var pen = new Pen(_area.Foreground ?? Brushes.Black, 1.5);
        foreach (var cursor in _others)
        {
            if (cursor.End > Document.TextLength)
            {
                continue;
            }

            if (cursor.Length > 0)
            {
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = cursor.Start, Length = cursor.Length }))
                {
                    drawingContext.FillRectangle(SelectionFill, rect);
                }
            }

            var line = Document.GetLineByOffset(cursor.Caret).LineNumber;
            if (textView.GetVisualLine(line) is null)
            {
                continue;
            }

            var position = new TextViewPosition(Document.GetLocation(cursor.Caret));
            var top = textView.GetVisualPosition(position, VisualYPosition.LineTop) - textView.ScrollOffset;
            var bottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom) - textView.ScrollOffset;
            drawingContext.DrawLine(pen, top, bottom);
        }
    }

    // Keeps the cursors apart (two that overlap become one) and puts the first of the list in the text area.
    private void Set(IReadOnlyList<EditorCursor> cursors)
    {
        var main = cursors[0];
        var kept = new List<EditorCursor> { main };
        foreach (var cursor in cursors.Skip(1).OrderBy(c => c.Start))
        {
            if (!kept.Any(k => cursor == k || (cursor.Start < k.End && k.Start < cursor.End) || (cursor.Length == 0 && cursor.Caret == k.Caret)))
            {
                kept.Add(cursor);
            }
        }

        _working = true;
        try
        {
            _others.Clear();
            _others.AddRange(kept.Skip(1));
            _area.Caret.Offset = main.Caret;
            _area.Selection = main.Length == 0 ? Selection.Create(_area, main.Caret, main.Caret) : Selection.Create(_area, main.Anchor, main.Caret);
            _area.Caret.Offset = main.Caret;
            _area.Caret.BringCaretToView();
        }
        finally
        {
            _working = false;
        }

        Redraw();
    }

    // Applies one replacement per cursor, from the top of the document down, as a single undo step.
    private void Edit(Func<EditorCursor, int, (int Offset, int Length, string Text)> change)
    {
        if (ReadOnly)
        {
            return;
        }

        var cursors = Cursors;
        var order = Enumerable.Range(0, cursors.Count).OrderBy(i => cursors[i].Start).ToArray();
        var after = new EditorCursor[cursors.Count];
        var changes = new List<(int Index, int Offset, int Length, string Text)>(cursors.Count);
        for (var n = 0; n < order.Length; n++)
        {
            var (offset, length, text) = change(cursors[order[n]], n);
            changes.Add((order[n], offset, length, text));
        }

        _working = true;
        try
        {
            using (Document.RunUpdate())
            {
                var delta = 0;
                var done = 0;
                foreach (var (index, offset, length, text) in changes)
                {
                    var start = Math.Max(offset, done);
                    var size = Math.Max(0, offset + length - start);
                    Document.Replace(start + delta, size, text);
                    var caret = start + delta + text.Length;
                    after[index] = new EditorCursor(caret, caret);
                    delta += text.Length - size;
                    done = start + size;
                }
            }
        }
        finally
        {
            _working = false;
        }

        Set(after);
    }

    private void Move(Func<int, int> to, bool extend)
    {
        Set([.. Cursors.Select(c =>
        {
            var caret = to(c.Caret);
            return new EditorCursor(extend ? c.Anchor : caret, caret);
        })]);
    }

    // Left and right without Shift first collapse a selection to the side the arrow points to.
    private void MoveSideways(LogicalDirection direction, bool word, bool extend)
    {
        Set([.. Cursors.Select(c =>
        {
            if (!extend && c.Length > 0)
            {
                var edge = direction == LogicalDirection.Backward ? c.Start : c.End;
                return new EditorCursor(edge, edge);
            }

            var caret = Step(c.Caret, direction, word);
            return new EditorCursor(extend ? c.Anchor : caret, caret);
        })]);
    }

    private int Step(int offset, LogicalDirection direction, bool word)
    {
        var next = TextUtilities.GetNextCaretPosition(Document, offset, direction, word ? CaretPositioningMode.WordStart : CaretPositioningMode.Normal);
        return next >= 0 ? next : direction == LogicalDirection.Backward ? 0 : Document.TextLength;
    }

    private int Vertically(int offset, int lines)
    {
        var location = Document.GetLocation(offset);
        var line = Document.GetLineByNumber(Math.Clamp(location.Line + lines, 1, Document.LineCount));
        return line.Offset + Math.Min(location.Column - 1, line.Length);
    }

    private EditorCursor? WordAt(int offset)
    {
        static bool Part(char c) => char.IsLetterOrDigit(c) || c == '_';

        var start = offset;
        while (start > 0 && Part(Document.GetCharAt(start - 1)))
        {
            start--;
        }

        var end = offset;
        while (end < Document.TextLength && Part(Document.GetCharAt(end)))
        {
            end++;
        }

        return end > start ? new EditorCursor(start, end) : null;
    }

    private string Selected() => string.Join(
        Environment.NewLine, Cursors.OrderBy(c => c.Start).Where(c => c.Length > 0).Select(c => Document.GetText(c.Start, c.Length)));

    private async Task CopyAsync(bool cut)
    {
        var text = Selected();
        if (text.Length == 0 || TopLevel.GetTopLevel(_area)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (cut)
        {
            Edit((cursor, _) => (cursor.Start, cursor.Length, string.Empty));
        }

        await ClipboardExtensions.SetTextAsync(clipboard, text);
    }

    // One line for each cursor is handed out in order; otherwise every cursor gets the whole text.
    private async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(_area)?.Clipboard is not { } clipboard
            || await ClipboardExtensions.TryGetTextAsync(clipboard) is not { Length: > 0 } text || Count == 1)
        {
            return;
        }

        var lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        var each = lines.Length == Count;
        Edit((cursor, n) => (cursor.Start, cursor.Length, each ? lines[n] : text));
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        // Control characters arrive as text on some systems; they are not typing.
        if (_others.Count == 0 || string.IsNullOrEmpty(e.Text) || e.Text.Any(c => char.IsControl(c)))
        {
            return;
        }

        Insert(e.Text);
        e.Handled = true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_others.Count == 0)
        {
            return;
        }

        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return; // AltGr types characters; column selection keys go to the editor
        }

        switch (e.Key)
        {
            case Key.Escape:
                Clear();
                break;
            case Key.Back:
                Edit((c, _) => c.Length > 0 ? (c.Start, c.Length, string.Empty) : Deletion(Step(c.Caret, LogicalDirection.Backward, control), c.Caret));
                break;
            case Key.Delete when !shift:
                Edit((c, _) => c.Length > 0 ? (c.Start, c.Length, string.Empty) : Deletion(c.Caret, Step(c.Caret, LogicalDirection.Forward, control)));
                break;
            case Key.Left:
                MoveSideways(LogicalDirection.Backward, control, shift);
                break;
            case Key.Right:
                MoveSideways(LogicalDirection.Forward, control, shift);
                break;
            case Key.Up when !control:
                Move(o => Vertically(o, -1), shift);
                break;
            case Key.Down when !control:
                Move(o => Vertically(o, 1), shift);
                break;
            case Key.Home when !control:
                Move(o => Document.GetLineByOffset(o).Offset, shift);
                break;
            case Key.End when !control:
                Move(o => Document.GetLineByOffset(o).EndOffset, shift);
                break;
            case Key.Enter when !control:
                Insert(Environment.NewLine);
                break;
            case Key.Tab when !control && !shift:
                Insert("\t");
                break;
            case Key.C when control:
                _ = CopyAsync(cut: false);
                break;
            case Key.X when control:
                _ = CopyAsync(cut: true);
                break;
            case Key.V when control:
                _ = PasteAsync();
                break;
            default:
                return;
        }

        e.Handled = true;

        static (int, int, string) Deletion(int from, int to) => (Math.Min(from, to), Math.Abs(to - from), string.Empty);
    }

    // Ctrl+Alt+click adds a cursor; any other press goes back to one.
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_area.TextView);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Alt))
        {
            Clear();
            return;
        }

        if (_area.TextView.GetPosition(point.Position + _area.TextView.ScrollOffset) is { } position)
        {
            Add(Document.GetOffset(position.Location));
            e.Handled = true;
        }
    }

    private void DropUnlessWorking()
    {
        if (!_working)
        {
            Clear();
        }
    }

    private void Redraw() => _area.TextView.InvalidateLayer(KnownLayer.Caret);
}
