using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Turns a model into the DDL of a dialect (RF-MDA-041, ADR-MDA-026): tables in the order of their foreign keys (the referenced
/// first), the foreign keys of a cycle added after the tables, and the notes of what the dialect could not carry over. Only a
/// preview: nothing reaches a database.
/// </summary>
internal sealed class GenerateSchemaScriptUseCase(IConnectorRegistry connectors) : IGenerateSchemaScriptUseCase
{
    public Result<SchemaScript> Execute(SchemaSnapshot model, string targetConnectorId)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(targetConnectorId) || !connectors.TryGet(new ConnectorId(targetConnectorId), out var connector))
        {
            return Error.NotFound("schema.target_unknown", "The target connector is not known.");
        }

        var statements = new List<SchemaScriptStatement>();
        var notes = new List<SchemaScriptNote>();
        var deferred = new List<(SchemaTable Table, SchemaForeignKey ForeignKey)>();
        foreach (var (table, skipped) in Order(model, notes))
        {
            var script = connector.AdminActions.BuildSchemaScript(new CreateTableChange(table, skipped), model.Dialect);
            if (script.IsFailure)
            {
                return script.Error!;
            }

            statements.AddRange(script.Value.Statements);
            notes.AddRange(script.Value.Notes);
            deferred.AddRange(skipped.Select(f => (table, f)));
        }

        foreach (var (table, foreignKey) in deferred)
        {
            var script = connector.AdminActions.BuildSchemaScript(new AddForeignKeyChange(table, foreignKey), model.Dialect);
            if (script.IsFailure)
            {
                return script.Error!;
            }

            statements.AddRange(script.Value.Statements);
            notes.AddRange(script.Value.Notes);
        }

        return new SchemaScript(statements, notes);
    }

    private static string Key(string? schema, string name) => schema is null ? name : schema + "." + name;

    /// <summary>
    /// Tables with the foreign keys to leave out of each. A table comes after the tables it refers to; in a cycle the table with
    /// the fewest pending references goes first and its pending foreign keys are deferred. A reference to a table that is not in
    /// the model is a blocking note.
    /// </summary>
    private static List<(SchemaTable Table, HashSet<SchemaForeignKey> Deferred)> Order(SchemaSnapshot model, List<SchemaScriptNote> notes)
    {
        var all = model.Tables.ToDictionary(t => Key(t.Schema, t.Name), StringComparer.Ordinal);
        var pending = model.Tables.OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
        var created = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(SchemaTable, HashSet<SchemaForeignKey>)>();
        foreach (var table in pending)
        {
            foreach (var foreignKey in table.ForeignKeys.Where(f => !all.ContainsKey(Key(f.ReferencedSchema, f.ReferencedTable))))
            {
                notes.Add(new("ddl.reference_missing", $"{Key(table.Schema, table.Name)}.{foreignKey.Name}",
                    $"The foreign key refers to {Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable)}, which is not in the model.", Blocking: true));
            }
        }

        while (pending.Count > 0)
        {
            int Missing(SchemaTable t) => t.ForeignKeys.Count(f => MissingFor(t, f, all, created));

            var next = pending.FirstOrDefault(t => Missing(t) == 0) ?? pending.OrderBy(Missing).First();
            var deferred = next.ForeignKeys.Where(f => MissingFor(next, f, all, created)).ToHashSet();
            result.Add((next, deferred));
            created.Add(Key(next.Schema, next.Name));
            pending.Remove(next);
        }

        return result;
    }

    private static bool MissingFor(SchemaTable table, SchemaForeignKey foreignKey, Dictionary<string, SchemaTable> all, HashSet<string> created)
    {
        var target = Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable);
        return target != Key(table.Schema, table.Name) && all.ContainsKey(target) && !created.Contains(target);
    }
}
