using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>One line of the completion list; accepting it replaces the word being typed.</summary>
internal sealed class SqlCompletionData(EditorCompletionItem item) : ICompletionData
{
    public IImage? Image => null;

    public string Text => item.Label;

    public object Content => item.Detail is { Length: > 0 } detail ? $"{item.Label}  ({item.Kind}, {detail})" : $"{item.Label}  ({item.Kind})";

    public object? Description => item.Detail;

    public double Priority => 0;

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        if (item.Snippet is { } snippet)
        {
            SqlSnippetWriter.Write(textArea, completionSegment.Offset, completionSegment.Length, snippet);
            return;
        }

        textArea.Document.Replace(completionSegment, item.InsertText);
    }
}
