using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Schema;

/// <summary>Renders a list of changes through the dialect of a connector, keeping the order and the notes.</summary>
internal static class SchemaScripts
{
    public static Result<SchemaScript> Render(IDatabaseConnector connector, IReadOnlyList<ISchemaChange> changes, IReadOnlyList<SchemaScriptNote> planNotes, string sourceDialect)
    {
        var statements = new List<SchemaScriptStatement>();
        var notes = new List<SchemaScriptNote>(planNotes);
        foreach (var change in changes)
        {
            var script = connector.AdminActions.BuildSchemaScript(change, sourceDialect);
            if (script.IsFailure)
            {
                return script.Error!;
            }

            statements.AddRange(script.Value.Statements);
            notes.AddRange(script.Value.Notes);
        }

        return new SchemaScript(statements, notes);
    }
}
