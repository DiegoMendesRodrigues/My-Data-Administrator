using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Presentation.ViewModels.Editor;

/// <summary>A suggestion shown by the editor.</summary>
/// <param name="Label">Text in the list.</param>
/// <param name="InsertText">Text that replaces the word being typed.</param>
/// <param name="Kind">Kind, as a short word (keyword, table, column...).</param>
/// <param name="Detail">Extra information, if any.</param>
public sealed record EditorCompletionItem(string Label, string InsertText, string Kind, string? Detail)
{
    /// <summary>Set when the suggestion is a code template: accepting it expands the template.</summary>
    public EditorSnippet? Snippet { get; init; }
}

/// <summary>A code template ready to be written in the editor.</summary>
/// <param name="Abbreviation">What was typed.</param>
/// <param name="Parts">Text, fields and caret.</param>
public sealed record EditorSnippet(string Abbreviation, IReadOnlyList<SqlSnippetPart> Parts);

/// <summary>The abbreviation before the caret and the template it stands for.</summary>
/// <param name="Start">Offset of the abbreviation.</param>
/// <param name="Length">Length of the abbreviation.</param>
/// <param name="Snippet">The template.</param>
public sealed record EditorSnippetMatch(int Start, int Length, EditorSnippet Snippet);

/// <summary>Suggestions for the word at the caret.</summary>
/// <param name="ReplaceStart">Offset where the word being typed starts.</param>
/// <param name="ReplaceLength">Length of the word being typed.</param>
/// <param name="Items">Suggestions, best first.</param>
public sealed record EditorCompletion(int ReplaceStart, int ReplaceLength, IReadOnlyList<EditorCompletionItem> Items);

/// <summary>Where the editor asks for suggestions (Ctrl+Space), without knowing the SQL engine.</summary>
public interface IEditorCompletionSource
{
    /// <summary>Suggestions at the caret, or <c>null</c> when there is nothing to offer there.</summary>
    Task<EditorCompletion?> GetCompletionAsync(CancellationToken cancellationToken);

    /// <summary>The template whose abbreviation is right before the caret (what Tab expands), or <c>null</c>.</summary>
    EditorSnippetMatch? MatchSnippet() => null;
}
