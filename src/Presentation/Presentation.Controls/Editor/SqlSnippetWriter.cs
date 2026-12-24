using AvaloniaEdit.Editing;
using AvaloniaEdit.Snippets;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>Writes a code template over its abbreviation; Tab then goes from field to field. Nothing runs.</summary>
internal static class SqlSnippetWriter
{
    public static void Write(TextArea area, int start, int length, EditorSnippet template)
    {
        var snippet = new Snippet();
        var fields = new Dictionary<string, SnippetReplaceableTextElement>(StringComparer.Ordinal);
        foreach (var part in template.Parts)
        {
            SnippetElement element = part.Kind switch
            {
                SqlSnippetPartKind.Caret => new SnippetCaretElement(),
                SqlSnippetPartKind.Field when fields.TryGetValue(part.Value, out var first) => new SnippetBoundElement { TargetElement = first },
                SqlSnippetPartKind.Field => fields[part.Value] = new SnippetReplaceableTextElement { Text = part.Value },
                _ => new SnippetTextElement { Text = part.Value },
            };
            snippet.Elements.Add(element);
        }

        using (area.Document.RunUpdate())
        {
            area.Document.Remove(start, length);
            area.Caret.Offset = start;
            area.ClearSelection();
            snippet.Insert(area);
        }
    }
}
