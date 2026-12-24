namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>What a field of a script stands for.</summary>
public enum ScriptFieldKind
{
    /// <summary><c>:name</c>: a value sent apart from the SQL.</summary>
    Parameter,

    /// <summary><c>${name}</c>: a piece of text written into the SQL before it runs.</summary>
    Variable,
}

/// <summary>A value the script asks for.</summary>
/// <param name="Name">The name, without <c>:</c> or <c>${}</c>.</param>
/// <param name="Kind">How the value reaches the server.</param>
public sealed record ScriptField(string Name, ScriptFieldKind Kind);

/// <summary>A statement with its parameters written the way the driver reads them.</summary>
/// <param name="Text">The statement to send.</param>
/// <param name="Names">The parameters it uses, once each.</param>
public sealed record BoundStatement(string Text, IReadOnlyList<string> Names);

/// <summary>
/// Finds <c>:name</c> and <c>${name}</c> in a script with the lexical rules of the dialect, so strings, quoted names and
/// comments are never touched (ADR-MDA-067). Relational dialects only.
/// </summary>
public interface ISqlParameterService
{
    /// <summary>The fields of the script, in the order they first appear; a repeated one comes once.</summary>
    IReadOnlyList<ScriptField> Find(string dialectId, string sql);

    /// <summary>Writes the values of the variables into the script; a variable without a value stays.</summary>
    string Substitute(string dialectId, string sql, IReadOnlyDictionary<string, string> variables);

    /// <summary>Rewrites the <c>:name</c> of one statement to the marker of the driver, for the names that have a value.</summary>
    BoundStatement Bind(string dialectId, string statement, IReadOnlyDictionary<string, object?> parameters);
}
