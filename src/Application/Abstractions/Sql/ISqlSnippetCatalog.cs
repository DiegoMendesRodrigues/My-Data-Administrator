namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>A code template: an abbreviation that expands to a command with fields to fill in.</summary>
/// <param name="Abbreviation">What is typed before Tab.</param>
/// <param name="Description">What it writes; empty for the built-in ones, whose text the interface supplies.</param>
/// <param name="Body">The command; <c>${name}</c> is a field and <c>${cursor}</c> is where the caret ends.</param>
public sealed record SqlSnippet(string Abbreviation, string Description, string Body);

/// <summary>What a piece of a template is.</summary>
public enum SqlSnippetPartKind
{
    /// <summary>Text written as it is.</summary>
    Text,

    /// <summary>A field to fill in; fields of the same name are filled together.</summary>
    Field,

    /// <summary>Where the caret stays at the end.</summary>
    Caret,
}

/// <summary>A piece of a template.</summary>
/// <param name="Kind">Kind.</param>
/// <param name="Value">The text, or the name of the field.</param>
public sealed record SqlSnippetPart(SqlSnippetPartKind Kind, string Value);

/// <summary>The templates that come with the application, by dialect. A template only writes text: it never runs.</summary>
public interface ISqlSnippetCatalog
{
    /// <summary>The templates of a dialect; none for the dialects that are not SQL.</summary>
    IReadOnlyList<SqlSnippet> BuiltIn(string dialectId);

    /// <summary>Splits a template body into text, fields and the caret position.</summary>
    IReadOnlyList<SqlSnippetPart> Parse(string body);
}
