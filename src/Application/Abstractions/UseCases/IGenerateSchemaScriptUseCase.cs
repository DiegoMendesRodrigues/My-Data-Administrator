using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Generates the DDL of a model for a dialect, for preview only (RF-MDA-041, ADR-MDA-026). It never runs anything.</summary>
public interface IGenerateSchemaScriptUseCase
{
    /// <summary>Executes the use case.</summary>
    /// <param name="model">The model (read from a database or from a file).</param>
    /// <param name="targetConnectorId">Connector whose dialect is the target.</param>
    /// <returns>The script with its notes, or a failure when the target cannot generate scripts or the model is not valid.</returns>
    Result<SchemaScript> Execute(SchemaSnapshot model, string targetConnectorId);
}
