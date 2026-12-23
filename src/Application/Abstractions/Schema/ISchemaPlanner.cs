using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>
/// Plans the changes of structure (ADR-MDA-026): the creation of a whole model and the comparison of two models. Pure: it reads
/// two snapshots and returns changes; the dialect of the target renders them as DDL and nothing is run.
/// </summary>
public interface ISchemaPlanner
{
    /// <summary>Creates every table of the model: the referenced tables first, a cycle's foreign keys added after the tables.</summary>
    /// <param name="model">The model.</param>
    /// <returns>Changes in order, with a note for each reference to a table outside the model.</returns>
    SchemaChangePlan PlanCreate(SchemaSnapshot model);

    /// <summary>Compares the desired structure with the current one and plans the changes that make the current one equal to the desired one.</summary>
    /// <param name="desired">The structure to reach (a model file or another database).</param>
    /// <param name="current">The structure now (the database to change).</param>
    /// <returns>The differences and the ordered changes.</returns>
    /// <param name="keepExtraTables">Whether tables that only the current structure has stay, instead of being dropped.</param>
    SchemaComparison Compare(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables = false);
}
