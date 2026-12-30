using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Dropping routines, triggers, sequences, types and synonyms, and editing a definition (ADR-MDA-093).</summary>
public sealed partial class RelationalAdminBuilder
{
    /// <summary>Refreshing blocks the readers of the materialized view until it ends.</summary>
    public const string NoteRefreshLocks = "refresh_locks";

    private bool IsMariaDb => _dialectId == "mariadb";

    private bool IsOracleFamily => flavor is AdminFlavor.Oracle or AdminFlavor.Firebird or AdminFlavor.Db2;

    /// <inheritdoc />
    public bool CanDropObject(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Procedure => IsOracleFamily || flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql,
        DatabaseObjectKind.Function => IsOracleFamily || flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql or AdminFlavor.DuckDb,
        DatabaseObjectKind.Trigger => IsOracleFamily || flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql or AdminFlavor.Sqlite,
        DatabaseObjectKind.Sequence => IsOracleFamily || flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.DuckDb || IsMariaDb,
        DatabaseObjectKind.DataType => IsOracleFamily || flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.DuckDb,
        DatabaseObjectKind.Synonym => flavor is AdminFlavor.SqlServer or AdminFlavor.Oracle or AdminFlavor.Db2,
        DatabaseObjectKind.Package => IsOracleFamily,
        _ => false,
    };

    /// <inheritdoc />
    public bool SupportsMaterializedViewRefresh => flavor is AdminFlavor.PostgreSql or AdminFlavor.Oracle or AdminFlavor.Db2;

    /// <inheritdoc />
    public Result<DatabaseCommand>? BuildTargetLookup(AdminActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind != AdminActionKind.DropObject || !RelationalObjectId.TryParse(request.TargetObjectId, out var target) || !CanDropObject(target.Kind))
        {
            return null;
        }

        var parts = target.Parts;
        switch (flavor, target.Kind)
        {
            // The signature shown in the interface is never written in the script: the server gives it again, quoted.
            case (AdminFlavor.PostgreSql, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure) when parts.Count == 2:
                return Lookup(
                    """
                    SELECT format('%s %I.%I(%s)', CASE p.prokind WHEN 'p' THEN 'PROCEDURE' ELSE 'FUNCTION' END, n.nspname, p.proname,
                        pg_catalog.pg_get_function_identity_arguments(p.oid))
                    FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
                    WHERE n.nspname = @schema AND p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')' = @name
                    """,
                    ("schema", parts[0]), ("name", parts[1]));
            case (AdminFlavor.PostgreSql, DatabaseObjectKind.DataType) when parts.Count == 2:
                return Lookup(
                    """
                    SELECT format('%s %I.%I', CASE t.typtype WHEN 'd' THEN 'DOMAIN' ELSE 'TYPE' END, n.nspname, t.typname)
                    FROM pg_catalog.pg_type t JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
                    WHERE n.nspname = @schema AND t.typname = @name
                    """,
                    ("schema", parts[0]), ("name", parts[1]));
            case (AdminFlavor.DuckDb, DatabaseObjectKind.Function) when parts.Count == 3:
                return Lookup(
                    """
                    SELECT DISTINCT CASE function_type WHEN 'table_macro' THEN 'MACRO TABLE' ELSE 'MACRO' END
                    FROM duckdb_functions()
                    WHERE database_name = $db AND schema_name = $schema AND function_name = $name AND function_type IN ('macro', 'table_macro')
                    """,
                    ("db", parts[0]), ("schema", parts[1]), ("name", parts[2]));
            // The owner of a trigger may differ from the owner of its table.
            case (AdminFlavor.Oracle, DatabaseObjectKind.Trigger) when parts.Count == 3:
                return Lookup(
                    """
                    SELECT 'TRIGGER "' || REPLACE(owner, '"', '""') || '"."' || REPLACE(trigger_name, '"', '""') || '"'
                    FROM all_triggers WHERE table_owner = :o AND table_name = :t AND trigger_name = :n
                    """,
                    ("o", parts[0]), ("t", parts[1]), ("n", parts[2]));
            case (AdminFlavor.Db2, DatabaseObjectKind.Trigger) when parts.Count == 3:
                return Lookup(
                    """
                    SELECT 'TRIGGER "' || REPLACE(RTRIM(TRIGSCHEMA), '"', '""') || '"."' || REPLACE(TRIGNAME, '"', '""') || '"'
                    FROM SYSCAT.TRIGGERS WHERE TABSCHEMA = @owner AND TABNAME = @table AND TRIGNAME = @name
                    """,
                    ("owner", parts[0]), ("table", parts[1]), ("name", parts[2]));
            case (AdminFlavor.Db2, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure) when parts.Count == 2:
                return Lookup(
                    """
                    SELECT 'SPECIFIC ' || CASE ROUTINETYPE WHEN 'P' THEN 'PROCEDURE' ELSE 'FUNCTION' END
                        || ' "' || REPLACE(RTRIM(ROUTINESCHEMA), '"', '""') || '"."' || REPLACE(SPECIFICNAME, '"', '""') || '"'
                    FROM SYSCAT.ROUTINES
                    WHERE ROUTINESCHEMA = @owner AND ROUTINENAME = @name AND ROUTINETYPE = @type AND ORIGIN IN ('Q', 'E', 'U')
                    """,
                    ("owner", parts[0]), ("name", parts[1]), ("type", target.Kind == DatabaseObjectKind.Procedure ? "P" : "F"));
            case (AdminFlavor.Firebird, DatabaseObjectKind.Function) when parts.Count == 1:
                return Lookup(
                    """
                    SELECT CASE WHEN RDB$LEGACY_FLAG = 1 THEN 'EXTERNAL FUNCTION' ELSE 'FUNCTION' END
                    FROM RDB$FUNCTIONS WHERE RDB$FUNCTION_NAME = @name AND RDB$PACKAGE_NAME IS NULL
                    """,
                    ("name", parts[0]));
            default:
                return null;
        }
    }

    private bool NeedsLookup(DatabaseObjectKind kind) => (flavor, kind) switch
    {
        (AdminFlavor.PostgreSql, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure or DatabaseObjectKind.DataType) => true,
        (AdminFlavor.DuckDb or AdminFlavor.Firebird, DatabaseObjectKind.Function) => true,
        (AdminFlavor.Oracle, DatabaseObjectKind.Trigger) => true,
        (AdminFlavor.Db2, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure or DatabaseObjectKind.Trigger) => true,
        _ => false,
    };

    /// <inheritdoc />
    public Result<AdminScript> Build(AdminActionRequest request, string resolvedTarget)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind != AdminActionKind.DropObject || !RelationalObjectId.TryParse(request.TargetObjectId, out var target))
        {
            return Error.Validation("admin.target_invalid", "The target object is not valid.");
        }

        return DropObject(target, resolvedTarget, []);
    }

    private static Result<DatabaseCommand> Lookup(string sql, params (string Name, string Value)[] parameters) =>
        new DatabaseCommand(sql, parameters.ToDictionary(p => p.Name, p => (object?)p.Value), 30, true);

    private Result<AdminScript> DropObject(RelationalObjectId target, string? resolved, List<string> notes)
    {
        var parts = target.Parts;
        if (!CanDropObject(target.Kind) || (parts.Count < 2 && flavor != AdminFlavor.Firebird))
        {
            return Error.Unsupported("admin.object_unsupported", "This object cannot be dropped here.");
        }

        if (NeedsLookup(target.Kind) && resolved is null)
        {
            return Error.Validation("admin.target_invalid", "The object was not found.");
        }

        var text = (flavor, target.Kind) switch
        {
            (AdminFlavor.PostgreSql, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure or DatabaseObjectKind.DataType) => "DROP " + resolved,
            (AdminFlavor.DuckDb or AdminFlavor.Firebird, DatabaseObjectKind.Function) => $"DROP {resolved} {Qualified(target)}",
            (AdminFlavor.Oracle, DatabaseObjectKind.Trigger) or (AdminFlavor.Db2, DatabaseObjectKind.Function or DatabaseObjectKind.Procedure or DatabaseObjectKind.Trigger) => "DROP " + resolved,
            (AdminFlavor.Firebird, DatabaseObjectKind.Trigger) => "DROP TRIGGER " + dialect.Quote(parts[^1]),
            (AdminFlavor.Firebird, DatabaseObjectKind.DataType) => "DROP DOMAIN " + Qualified(target),
            (AdminFlavor.Db2, DatabaseObjectKind.Package) => "DROP MODULE " + Qualified(target),
            (AdminFlavor.Db2, DatabaseObjectKind.Synonym) => "DROP ALIAS " + Qualified(target),
            (AdminFlavor.Oracle, DatabaseObjectKind.Synonym) when parts[0] == "PUBLIC" => "DROP PUBLIC SYNONYM " + dialect.Quote(parts[^1]),
            (_, DatabaseObjectKind.Package) => "DROP PACKAGE " + Qualified(target),
            (AdminFlavor.PostgreSql, DatabaseObjectKind.Trigger) when parts.Count == 3 =>
                $"DROP TRIGGER {dialect.Quote(parts[2])} ON {dialect.Quote(parts[0])}.{dialect.Quote(parts[1])}",
            (_, DatabaseObjectKind.Trigger) => $"DROP TRIGGER {dialect.Quote(parts[0])}.{dialect.Quote(parts[^1])}",
            (_, DatabaseObjectKind.Procedure) => "DROP PROCEDURE " + Qualified(target),
            (_, DatabaseObjectKind.Function) => "DROP FUNCTION " + Qualified(target),
            (_, DatabaseObjectKind.Sequence) => "DROP SEQUENCE " + Qualified(target),
            (_, DatabaseObjectKind.DataType) => "DROP TYPE " + Qualified(target),
            (_, DatabaseObjectKind.Synonym) => "DROP SYNONYM " + Qualified(target),
            _ => null,
        };
        if (text is null)
        {
            return Error.Unsupported("admin.object_unsupported", "This object cannot be dropped here.");
        }

        if (flavor is AdminFlavor.MySql or AdminFlavor.Oracle)
        {
            notes.Add(NoteImplicitCommit);
        }

        return new AdminScript(text, true, string.Join('.', parts), notes);
    }

    private Result<AdminScript> RefreshView(RelationalObjectId target, List<string> notes)
    {
        if (!SupportsMaterializedViewRefresh || target.Kind != DatabaseObjectKind.MaterializedView)
        {
            return Error.Unsupported("admin.refresh_unsupported", "This database cannot refresh this object.");
        }

        notes.Add(NoteRefreshLocks);
        var name = Qualified(target);
        var text = flavor switch
        {
            // The quoted name goes inside a text literal: quotes are doubled after the name is quoted.
            AdminFlavor.Oracle => $"BEGIN DBMS_MVIEW.REFRESH('{name.Replace("'", "''", StringComparison.Ordinal)}'); END;",
            AdminFlavor.Db2 => "REFRESH TABLE " + name,
            _ => "REFRESH MATERIALIZED VIEW " + name,
        };
        if (flavor == AdminFlavor.Oracle)
        {
            notes.Add(NoteImplicitCommit);
        }

        return new AdminScript(text, false, string.Join('.', target.Parts), notes);
    }

    /// <inheritdoc />
    public bool CanEditDefinition(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.View => true,
        DatabaseObjectKind.MaterializedView => flavor == AdminFlavor.PostgreSql,
        DatabaseObjectKind.Procedure => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql or AdminFlavor.Oracle,
        DatabaseObjectKind.Function => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql or AdminFlavor.DuckDb or AdminFlavor.Oracle,
        DatabaseObjectKind.Trigger => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql or AdminFlavor.Sqlite or AdminFlavor.Oracle,
        DatabaseObjectKind.Package => flavor is AdminFlavor.Oracle or AdminFlavor.Firebird,
        _ => false,
    };

    /// <inheritdoc />
    public Result<string> BuildObjectDefinitionForEdit(string objectId, string createScript)
    {
        ArgumentNullException.ThrowIfNull(createScript);
        if (!RelationalObjectId.TryParse(objectId, out var target) || !CanEditDefinition(target.Kind))
        {
            return Error.Unsupported("admin.edit_unsupported", "The definition of this object cannot be edited here.");
        }

        var script = createScript.Trim();
        var isView = target.Kind == DatabaseObjectKind.View;
        switch (flavor)
        {
            case AdminFlavor.SqlServer:
                return ReplaceCreate(script, "CREATE OR ALTER");
            case AdminFlavor.DuckDb:
                return ReplaceCreate(script, "CREATE OR REPLACE");
            case AdminFlavor.PostgreSql when isView:
                return ReplaceCreate(script, "CREATE OR REPLACE");

            // pg_get_functiondef already writes CREATE OR REPLACE.
            case AdminFlavor.PostgreSql when target.Kind is DatabaseObjectKind.Function or DatabaseObjectKind.Procedure:
                return script;
            case AdminFlavor.PostgreSql when target.Kind == DatabaseObjectKind.MaterializedView:
                return Recreate("DROP MATERIALIZED VIEW " + Qualified(target), script);
            case AdminFlavor.PostgreSql:
                return Recreate($"DROP TRIGGER {dialect.Quote(target.Parts[^1])} ON {dialect.Quote(target.Parts[0])}.{dialect.Quote(target.Parts[1])}", script);
            case AdminFlavor.Sqlite:
                var drop = isView ? "DROP VIEW " + Qualified(target) : $"DROP TRIGGER {dialect.Quote(target.Parts[0])}.{dialect.Quote(target.Parts[^1])}";
                return Recreate(drop, script);
            case AdminFlavor.MySql when isView || IsMariaDb:
                return isView ? ReplaceCreate(script, "CREATE OR REPLACE") : Delimited(ReplaceCreate(script, "CREATE OR REPLACE"));
            case AdminFlavor.MySql:
                var name = target.Kind == DatabaseObjectKind.Trigger
                    ? $"TRIGGER {dialect.Quote(target.Parts[0])}.{dialect.Quote(target.Parts[^1])}"
                    : (target.Kind == DatabaseObjectKind.Procedure ? "PROCEDURE " : "FUNCTION ") + Qualified(target);
                return $"DROP {name};\n" + Delimited(script);

            // DBMS_METADATA writes CREATE OR REPLACE, and each PL/SQL unit of a package already ends with its own /.
            case AdminFlavor.Oracle:
                var replaced = ReplaceCreate(script, "CREATE OR REPLACE");
                return isView || replaced.EndsWith("\n/", StringComparison.Ordinal) ? replaced : replaced + "\n/";

            // Only views: the splitter cannot keep a SQL PL body in one statement yet.
            case AdminFlavor.Db2:
                return ReplaceCreate(script, "CREATE OR REPLACE");
            case AdminFlavor.Firebird when isView:
                return ReplaceCreate(script, "CREATE OR ALTER");
            case AdminFlavor.Firebird:
                return ReplaceFirst(ReplaceFirst(script, "\nCREATE PACKAGE ", "\nCREATE OR ALTER PACKAGE "), "\n\nCREATE PACKAGE BODY ", "\n\nRECREATE PACKAGE BODY ");
            default:
                return Error.Unsupported("admin.edit_unsupported", "The definition of this object cannot be edited here.");
        }
    }

    private static string ReplaceFirst(string text, string what, string with)
    {
        var at = text.IndexOf(what, StringComparison.Ordinal);
        return at < 0 ? text : string.Concat(text.AsSpan(0, at), with, text.AsSpan(at + what.Length));
    }

    private static string Recreate(string drop, string script) => $"BEGIN;\n{drop};\n{Terminated(script)}\nCOMMIT;";

    private static string Terminated(string script) => script.EndsWith(';') ? script : script + ";";

    private static string Delimited(string script) => $"DELIMITER $$\n{script.TrimEnd(';')}$$\nDELIMITER ;";

    // Only the first CREATE, after any comments; a script that does not start with one is returned as it is.
    private static string ReplaceCreate(string script, string with)
    {
        var match = LeadingCreate().Match(script);
        return match.Success ? script[..match.Groups["create"].Index] + with + script[(match.Groups["create"].Index + 6)..] : script;
    }

    [GeneratedRegex(@"\A(?:\s|--[^\n]*\n|/\*.*?\*/)*(?<create>CREATE)\b(?!\s+OR\s)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LeadingCreate();
}
