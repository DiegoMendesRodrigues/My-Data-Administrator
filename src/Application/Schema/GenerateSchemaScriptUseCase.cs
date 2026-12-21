using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Turns a model into the DDL of a dialect (RF-MDA-041, ADR-MDA-026): the planner orders the tables by their foreign keys, the
/// target's dialect renders each change, and the notes of what the dialect could not carry over are kept. Only a preview:
/// nothing reaches a database.
/// </summary>
internal sealed class GenerateSchemaScriptUseCase(IConnectorRegistry connectors, ISchemaPlanner planner) : IGenerateSchemaScriptUseCase
{
    public Result<SchemaScript> Execute(SchemaSnapshot model, string targetConnectorId)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(targetConnectorId) || !connectors.TryGet(new ConnectorId(targetConnectorId), out var connector))
        {
            return Error.NotFound("schema.target_unknown", "The target connector is not known.");
        }

        var plan = planner.PlanCreate(model);
        return SchemaScripts.Render(connector, plan.Changes, plan.Notes, model.Dialect);
    }
}
