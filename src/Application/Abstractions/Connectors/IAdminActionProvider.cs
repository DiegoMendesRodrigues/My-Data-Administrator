using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Generates the script of an administrative action for one dialect (ADR-MDA-020). The script is plain text with every
/// identifier quoted by the dialect; names and types are validated here, so nothing the user typed reaches the text raw.
/// </summary>
public interface IAdminActionProvider
{
    /// <summary>Builds the script; fails with a validation error for a bad name or type, or an unsupported action.</summary>
    Result<AdminScript> Build(AdminActionRequest request);

    /// <summary>Whether the database has schemas that can be created and dropped (ADR-MDA-093).</summary>
    bool SupportsSchemas => false;

    /// <summary>Whether an object of this kind (routine, trigger, sequence, type, synonym) can be dropped.</summary>
    bool CanDropObject(DatabaseObjectKind kind) => false;

    /// <summary>What can be set in a sequence; <see cref="Contracts.Admin.SequenceOptions.None"/> where there are none.</summary>
    Contracts.Admin.SequenceOptions SequenceOptions => Contracts.Admin.SequenceOptions.None;

    /// <summary>
    /// A read of the current settings of a sequence, as one row: start, increment, minimum, maximum, cycle (1 or 0) and
    /// cache, with NULL for what the database does not tell; <c>null</c> when sequences cannot be altered.
    /// </summary>
    Result<DatabaseCommand>? BuildSequenceRead(string objectId) => null;

    /// <summary>A model of a new function or procedure, ready to be completed and run; <c>null</c> where there is none.</summary>
    string? BuildRoutineTemplate(DatabaseObjectKind kind) => null;

    /// <summary>Whether a materialized view can be refreshed.</summary>
    bool SupportsMaterializedViewRefresh => false;

    /// <summary>
    /// A read that gives the exact target of the action from the catalog (the signature of a routine, whether a type is a
    /// domain), as one row with one text; <c>null</c> when the object ID is enough. The text comes from the server, quoted by it.
    /// </summary>
    Result<DatabaseCommand>? BuildTargetLookup(AdminActionRequest request) => null;

    /// <summary>Builds the script of an action that had a <see cref="BuildTargetLookup"/>, with what it returned.</summary>
    Result<AdminScript> Build(AdminActionRequest request, string resolvedTarget) => Build(request);

    /// <summary>Whether the definition of an object of this kind can be turned into a script to edit it.</summary>
    bool CanEditDefinition(DatabaseObjectKind kind) => false;

    /// <summary>
    /// Turns the creation script of an object into the script that replaces it, to be edited and run by the user. Runs nothing.
    /// </summary>
    Result<string> BuildObjectDefinitionForEdit(string objectId, string createScript) =>
        Error.Unsupported("admin.edit_unsupported", "The definition of this object cannot be edited here.");

    /// <summary>Whether a single table can be vacuumed.</summary>
    bool SupportsVacuumTable => false;

    /// <summary>Whether the whole database can be vacuumed.</summary>
    bool SupportsVacuumDatabase => false;

    /// <summary>What the table designer offers, or <c>null</c> when this database has no designer (ADR-MDA-060).</summary>
    TableDesignerProfile? DesignerProfile => null;

    /// <summary>A command of <paramref name="table"/> to start from in the editor; nothing runs (ADR-MDA-062).</summary>
    Result<string> BuildStatementTemplate(SqlTemplateKind kind, SchemaTable table) =>
        Error.Unsupported("sql.template_unsupported", "This command is not available for this database.");

    /// <summary>
    /// Renders a change of structure as DDL for this dialect (ADR-MDA-026). <paramref name="sourceDialect"/> is the dialect the
    /// model was read from: the same dialect keeps the native types, defaults and checks as they are; another one goes through
    /// the portable types and reports what has no equivalent as notes.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="sourceDialect">Dialect of the model.</param>
    /// <returns>The script, or a failure for a name or change that is not valid or not supported.</returns>
    Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect);

    /// <summary>The read that answers a question about the rows, as one row with one count or length (ADR-MDA-073).</summary>
    Result<DatabaseCommand> BuildSchemaProbe(SchemaProbe probe) =>
        Error.Unsupported("schema.probe_unsupported", "This check of the rows is not available for this database.");
}
