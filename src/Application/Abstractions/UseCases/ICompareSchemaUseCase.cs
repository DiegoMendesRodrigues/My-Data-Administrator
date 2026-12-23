using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Compares two structures and proposes the script that turns the current one into the desired one (RF-MDA-042). Nothing is run.</summary>
public interface ICompareSchemaUseCase
{
    /// <summary>Executes the use case.</summary>
    /// <param name="desired">The structure to reach (a model file or another database).</param>
    /// <param name="current">The structure now; its dialect is the one of the script.</param>
    /// <param name="keepExtraTables">Whether tables that only the current structure has stay, instead of being dropped.</param>
    /// <returns>The differences and the proposed script, or a failure when the dialect of <paramref name="current"/> cannot generate scripts.</returns>
    Result<SchemaPlan> Execute(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables = false);
}
