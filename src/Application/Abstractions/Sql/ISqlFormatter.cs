namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>What the editor can do to the text of a script.</summary>
public enum SqlTextTransform
{
    /// <summary>One clause per line and keywords in upper case.</summary>
    Format,

    /// <summary>Upper case outside strings, quoted identifiers and comments.</summary>
    Upper,

    /// <summary>Lower case outside strings, quoted identifiers and comments.</summary>
    Lower,

    /// <summary>Repeated spaces become one and lines lose the spaces at both ends.</summary>
    RemoveSpaces,

    /// <summary>Lines lose the spaces at the start.</summary>
    TrimStart,

    /// <summary>Lines lose the spaces at the end.</summary>
    TrimEnd,
}

/// <summary>Rewrites SQL text without changing what it means: strings, quoted identifiers and comments stay as they are.</summary>
public interface ISqlFormatter
{
    /// <summary>The new text; the same one when it cannot be read safely.</summary>
    string Apply(string dialectId, string sql, SqlTextTransform transform);
}
