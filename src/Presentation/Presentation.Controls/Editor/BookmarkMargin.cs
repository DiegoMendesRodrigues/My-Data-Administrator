using Avalonia;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// The margin that shows the marked lines of a file of a project and marks a line on click (RF-MDA-027). Screen readers may not
/// announce it: the list of bookmarks of the project panel is the accessible way.
/// </summary>
public sealed class BookmarkMargin : AbstractMargin
{
    private static readonly IBrush Mark = new SolidColorBrush(Color.FromRgb(0x2E, 0x86, 0xC1));
    private readonly IBookmarkableDocument _document;

    /// <summary>Creates the margin of a document.</summary>
    public BookmarkMargin(IBookmarkableDocument document)
    {
        _document = document;
        Cursor = new Cursor(StandardCursorType.Hand);
        AutomationProperties.SetName(this, Strings.ProjectBookmarks);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(14, 0);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (TextView is not { VisualLinesValid: true } view)
        {
            return;
        }

        var marked = _document.Marks.Select(m => m.Line).ToHashSet();
        foreach (var line in view.VisualLines.Where(l => marked.Contains(l.FirstDocumentLine.LineNumber)))
        {
            var top = line.VisualTop - view.VerticalOffset;
            context.DrawEllipse(Mark, null, new Point(7, top + (view.DefaultLineHeight / 2)), 4.5, 4.5);
        }
    }

    /// <inheritdoc />
    protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
    {
        if (oldTextView is not null)
        {
            oldTextView.VisualLinesChanged -= OnVisualLinesChanged;
        }

        base.OnTextViewChanged(oldTextView, newTextView);
        if (newTextView is not null)
        {
            newTextView.VisualLinesChanged += OnVisualLinesChanged;
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        if (TextView is { } view && view.GetVisualLineFromVisualTop(e.GetPosition(view).Y + view.VerticalOffset) is { } line)
        {
            _document.ToggleMark(line.FirstDocumentLine.LineNumber);
            e.Handled = true;
        }
    }

    private void OnVisualLinesChanged(object? sender, EventArgs e) => InvalidateVisual();
}
