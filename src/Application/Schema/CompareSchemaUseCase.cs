using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Compares two structures (RF-MDA-042, ADR-MDA-026): the planner finds the differences and orders the changes, the dialect of the
/// current database renders them, and what the dialect cannot express (SQLite cannot alter a column, a type with no equivalent) comes
/// back as an incompatibility. The script is a proposal; this use case never touches a database.
/// </summary>
internal sealed class CompareSchemaUseCase(IConnectorRegistry connectors, ISchemaPlanner planner) : ICompareSchemaUseCase
{
    public Result<SchemaPlan> Execute(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables = false)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(current);
        if (!connectors.TryGet(new ConnectorId(current.Dialect), out var connector))
        {
            return Error.NotFound("schema.target_unknown", "The connector of the current structure is not known.");
        }

        var comparison = planner.Compare(desired, current, keepExtraTables);
        var script = SchemaScripts.Render(connector, comparison.Plan.Changes, comparison.Plan.Notes, desired.Dialect);
        if (script.IsFailure)
        {
            return script.Error!;
        }

        var differences = new List<SchemaDifference>(comparison.Differences);
        differences.AddRange(script.Value.Notes.Where(n => n.Blocking).Select(n => new SchemaDifference(SchemaDifferenceClass.Incompatibility, n.Code, n.Target, n.Message, Destructive: false)));
        return new SchemaPlan(differences, script.Value);
    }
}
