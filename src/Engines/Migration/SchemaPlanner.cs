using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>Plans the creation of a model and the comparison of two models (ADR-MDA-026). Pure: nothing here reaches a database.</summary>
internal sealed class SchemaPlanner : ISchemaPlanner
{
    /// <inheritdoc />
    public SchemaChangePlan PlanCreate(SchemaSnapshot model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var all = model.Tables.Select(t => SchemaOrder.Key(t.Schema, t.Name)).ToHashSet(StringComparer.Ordinal);
        var notes = model.Tables
            .SelectMany(t => t.ForeignKeys.Where(f => !all.Contains(SchemaOrder.Key(f.ReferencedSchema, f.ReferencedTable))).Select(f => (Table: t, ForeignKey: f)))
            .Select(p => new SchemaScriptNote("ddl.reference_missing", $"{SchemaOrder.Key(p.Table.Schema, p.Table.Name)}.{p.ForeignKey.Name}",
                $"The foreign key refers to {SchemaOrder.Key(p.ForeignKey.ReferencedSchema, p.ForeignKey.ReferencedTable)}, which is not in the model.", Blocking: true))
            .ToList();

        var changes = new List<ISchemaChange>();
        var deferred = new List<ISchemaChange>();
        foreach (var (table, skipped) in SchemaOrder.Order(model.Tables.ToList()))
        {
            changes.Add(new CreateTableChange(table, skipped));
            deferred.AddRange(skipped.Select(f => new AddForeignKeyChange(table, f)));
        }

        changes.AddRange(deferred);
        return new SchemaChangePlan(changes, notes);
    }

    /// <inheritdoc />
    public SchemaComparison Compare(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables = false) =>
        SchemaComparer.Compare(desired, current, keepExtraTables);
}
