using MyDataAdministrator.Application.Contracts.Catalog;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>An action and the statement it writes.</summary>
/// <param name="Action">What the form asks.</param>
/// <param name="Script">The statement.</param>
public sealed record CatalogStatement(CatalogAction Action, Func<CatalogScriptContext, string> Script);

/// <summary>Short forms to declare the folders of a relational catalog.</summary>
public static class CatalogDefinitions
{
    /// <summary>A folder of a group with its read and actions.</summary>
    public static CatalogQuery Folder(CatalogFolderKind kind, CatalogGroup group, string listSql, params CatalogStatement[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        return new CatalogQuery(new CatalogFolder(kind, group, [.. actions.Select(a => a.Action)]), listSql)
        {
            Scripts = actions.ToDictionary(a => a.Action.Kind, a => a.Script),
        };
    }

    /// <summary>A folder of the database.</summary>
    public static CatalogQuery Database(CatalogFolderKind kind, string listSql, params CatalogStatement[] actions) =>
        Folder(kind, CatalogGroup.Database, listSql, actions);

    /// <summary>A folder of system information, read only unless actions are given.</summary>
    public static CatalogQuery Info(CatalogFolderKind kind, string listSql, params CatalogStatement[] actions) =>
        Folder(kind, CatalogGroup.SystemInfo, listSql, actions);

    /// <summary>A folder of administration.</summary>
    public static CatalogQuery Administer(CatalogFolderKind kind, string listSql, params CatalogStatement[] actions) =>
        Folder(kind, CatalogGroup.Administer, listSql, actions);

    /// <summary>Creating an object with a form.</summary>
    public static CatalogStatement Create(Func<CatalogScriptContext, string> script, params CatalogParameter[] parameters) =>
        new(new CatalogAction(CatalogActionKind.Create, false, false, parameters), script);

    /// <summary>The statement is only shown to be copied.</summary>
    public static CatalogStatement CopyOnly(CatalogStatement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return statement with { Action = statement.Action with { CopyOnly = true } };
    }

    /// <summary>Dropping the object; destructive.</summary>
    public static CatalogStatement Drop(Func<CatalogScriptContext, string> script) =>
        new(new CatalogAction(CatalogActionKind.Drop, true, true, []), script);

    /// <summary>An action on the object without a form.</summary>
    public static CatalogStatement On(CatalogActionKind kind, Func<CatalogScriptContext, string> script, params CatalogParameter[] parameters) =>
        new(new CatalogAction(kind, true, false, parameters), script);

    /// <summary>A required name.</summary>
    public static CatalogParameter Name(string name = "name") => new(name, CatalogParameterType.Identifier);

    /// <summary>A name that may be left empty.</summary>
    public static CatalogParameter OptionalName(string name) => new(name, CatalogParameterType.Identifier, Required: false);

    /// <summary>One of the values; the first is the default.</summary>
    public static CatalogParameter Choice(string name, params string[] choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return new CatalogParameter(name, CatalogParameterType.Choice, Choices: choices, Default: choices[0]);
    }
}
