using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.TestSupport;

/// <summary>Helpers of the round-trip tests: model → DDL → empty database → reverse engineering = the model (RF-MDA-040, RF-MDA-041).</summary>
internal static class SchemaRoundTrip
{
    /// <summary>The statements that create <paramref name="model"/> in the connector's dialect; the tables go referenced first (no cycles in the tests).</summary>
    public static IReadOnlyList<string> Script(IDatabaseConnector connector, SchemaSnapshot model)
    {
        var statements = new List<string>();
        var pending = model.Tables.ToList();
        var created = new HashSet<string>();
        while (pending.Count > 0)
        {
            var next = pending.First(t => t.ForeignKeys.All(f => f.ReferencedTable == t.Name || created.Contains(f.ReferencedTable)));
            var script = connector.AdminActions.BuildSchemaScript(new CreateTableChange(next), model.Dialect);
            Assert.True(script.IsSuccess, script.Error?.ToString());
            Assert.False(script.Value.HasBlockingNotes, string.Join("; ", script.Value.Notes.Select(n => n.Message)));
            statements.AddRange(script.Value.Statements.Select(s => s.Text));
            created.Add(next.Name);
            pending.Remove(next);
        }

        return statements;
    }

    /// <summary>The structure as text, without the server version and the database name, to compare two reads.</summary>
    public static string Canonical(SchemaSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot with { ServerVersion = null, DatabaseName = null, Warnings = [] });

    /// <summary>The comparison of two reads of the same structure finds nothing to change and nothing it could not check by mistake (RF-MDA-042).</summary>
    public static void AssertNoDifferences(SchemaSnapshot original, SchemaSnapshot again)
    {
        var comparison = new SchemaPlanner().Compare(original, again);
        Assert.True(
            comparison.Plan.Changes.Count == 0 && comparison.Differences.All(d => d.Class == SchemaDifferenceClass.NotVerifiable),
            string.Join("; ", comparison.Differences.Select(d => $"{d.Code} {d.Target}: {d.Description}")));
    }
}
