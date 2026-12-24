using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

// The code templates of the editor: Tab after an abbreviation, or Ctrl+Space. They only write text.
public sealed partial class SessionWorkspaceViewModel
{
    /// <inheritdoc />
    public EditorSnippetMatch? MatchSnippet()
    {
        if (_snippets is null)
        {
            return null;
        }

        var caret = Document.CaretOffset;
        var from = Math.Max(0, caret - 41);
        var before = Document.GetText(from, caret - from);
        var length = 0;
        while (length < before.Length && IsAbbreviationCharacter(before[before.Length - length - 1]))
        {
            length++;
        }

        if (length == 0 || (length < before.Length && before[before.Length - length - 1] is '.' or '$'))
        {
            return null;
        }

        var dialect = _dialects.Resolve(Profile.ConnectorId).Id;
        var typed = before[^length..];
        var found = _snippets.For(dialect).FirstOrDefault(s => string.Equals(s.Abbreviation, typed, StringComparison.OrdinalIgnoreCase));
        if (found is null || !_completion.Analyze(dialect, Document.GetText(), caret).CanComplete)
        {
            return null;
        }

        return new EditorSnippetMatch(caret - length, length, new EditorSnippet(found.Abbreviation, _snippets.Parse(found.Body)));
    }

    private static bool IsAbbreviationCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';

    // The exact abbreviation goes first; the others that start like it, after the words of the dialect.
    private void AddSnippetSuggestions(List<EditorCompletionItem> suggestions, string dialect, string text, SqlCompletionContext context)
    {
        if (_snippets is null || context.Qualifier is not null)
        {
            return;
        }

        var prefix = text.Substring(context.ReplaceStart, context.ReplaceLength);
        foreach (var snippet in _snippets.For(dialect).Where(s => s.Abbreviation.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            var item = new EditorCompletionItem(snippet.Abbreviation, snippet.Abbreviation, Strings.SnippetKind, snippet.Description)
            {
                Snippet = new EditorSnippet(snippet.Abbreviation, _snippets.Parse(snippet.Body)),
            };
            if (string.Equals(snippet.Abbreviation, prefix, StringComparison.OrdinalIgnoreCase))
            {
                suggestions.Insert(0, item);
            }
            else
            {
                suggestions.Add(item);
            }
        }
    }
}
