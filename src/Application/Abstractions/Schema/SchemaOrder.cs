using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>
/// Orders tables by their foreign keys (the referenced first), deferring the foreign keys of a cycle. Used by the schema
/// script (ADR-MDA-026) and by the data generator (ADR-MDA-077).
/// </summary>
public static class SchemaOrder
{
    /// <summary>The name a table is known by: <c>schema.name</c>, or only the name.</summary>
    public static string Key(string? schema, string name) => schema is null ? name : schema + "." + name;

    /// <summary>Whether the rows of a table may leave a foreign key empty: all its columns accept NULL.</summary>
    public static bool IsOptional(SchemaTable table, SchemaForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(foreignKey);
        return foreignKey.Columns.All(name => table.Columns.Any(c => c.IsNullable && string.Equals(c.Name, name, StringComparison.Ordinal)));
    }

    /// <summary>
    /// A table comes after the tables it refers to; a reference to itself or to a table outside <paramref name="tables"/> does not
    /// count. In a cycle, the table with the fewest mandatory pending references goes first (then the fewest of any kind), and its
    /// pending foreign keys are deferred.
    /// </summary>
    /// <param name="tables">Tables to order.</param>
    /// <param name="satisfied">Foreign keys that need nothing to be created first (the referenced table already has rows).</param>
    public static IReadOnlyList<(SchemaTable Table, IReadOnlySet<SchemaForeignKey> Deferred)> Order(
        IReadOnlyList<SchemaTable> tables, Func<SchemaTable, SchemaForeignKey, bool>? satisfied = null)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var nodes = tables
            .OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal)
            .Select(t => new Node(t)).ToList();
        var byKey = nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);

        // What each table waits for is counted once; creating a table takes it off the ones that wait for it.
        foreach (var node in nodes)
        {
            foreach (var foreignKey in node.Table.ForeignKeys)
            {
                if (!byKey.TryGetValue(Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable), out var target) || target == node)
                {
                    continue;
                }

                node.References.Add((foreignKey, target));
                if (satisfied?.Invoke(node.Table, foreignKey) != true)
                {
                    var mandatory = IsOptional(node.Table, foreignKey) ? 0 : 1;
                    node.Missing++;
                    node.Mandatory += mandatory;
                    target.Waiting.Add((node, mandatory));
                }
            }
        }

        var result = new List<(SchemaTable, IReadOnlySet<SchemaForeignKey>)>(nodes.Count);
        while (nodes.Count > 0)
        {
            var index = nodes.FindIndex(n => n.Missing == 0);
            if (index < 0)
            {
                index = 0;
                for (var i = 1; i < nodes.Count; i++)
                {
                    if ((nodes[i].Mandatory, nodes[i].Missing).CompareTo((nodes[index].Mandatory, nodes[index].Missing)) < 0)
                    {
                        index = i;
                    }
                }
            }

            var next = nodes[index];
            nodes.RemoveAt(index);
            result.Add((next.Table, next.References.Where(r => !r.Target.Created).Select(r => r.Key).ToHashSet()));
            next.Created = true;
            foreach (var (waiting, mandatory) in next.Waiting)
            {
                waiting.Missing--;
                waiting.Mandatory -= mandatory;
            }
        }

        return result;
    }

    private sealed class Node(SchemaTable table)
    {
        public SchemaTable Table { get; } = table;

        public string Key { get; } = SchemaOrder.Key(table.Schema, table.Name);

        /// <summary>The foreign keys to other tables of the list.</summary>
        public List<(SchemaForeignKey Key, Node Target)> References { get; } = [];

        /// <summary>The tables with a reference to this one still to be satisfied, once per foreign key.</summary>
        public List<(Node Table, int Mandatory)> Waiting { get; } = [];

        public int Missing { get; set; }

        public int Mandatory { get; set; }

        public bool Created { get; set; }
    }
}
