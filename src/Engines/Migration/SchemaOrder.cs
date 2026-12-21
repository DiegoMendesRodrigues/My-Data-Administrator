using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>Orders tables by their foreign keys (the referenced first), deferring the foreign keys of a cycle.</summary>
internal static class SchemaOrder
{
    public static string Key(string? schema, string name) => schema is null ? name : schema + "." + name;

    /// <summary>
    /// A table comes after the tables it refers to; a reference to itself or to a table outside <paramref name="tables"/> does not
    /// count. In a cycle the table with the fewest pending references goes first and its pending foreign keys are deferred.
    /// </summary>
    public static List<(SchemaTable Table, HashSet<SchemaForeignKey> Deferred)> Order(IReadOnlyList<SchemaTable> tables)
    {
        var all = tables.ToDictionary(t => Key(t.Schema, t.Name), StringComparer.Ordinal);
        var pending = tables.OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
        var created = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(SchemaTable, HashSet<SchemaForeignKey>)>();
        while (pending.Count > 0)
        {
            int Missing(SchemaTable t) => t.ForeignKeys.Count(f => IsPending(t, f, all, created));

            var next = pending.FirstOrDefault(t => Missing(t) == 0) ?? pending.OrderBy(Missing).First();
            result.Add((next, next.ForeignKeys.Where(f => IsPending(next, f, all, created)).ToHashSet()));
            created.Add(Key(next.Schema, next.Name));
            pending.Remove(next);
        }

        return result;
    }

    private static bool IsPending(SchemaTable table, SchemaForeignKey foreignKey, Dictionary<string, SchemaTable> all, HashSet<string> created)
    {
        var target = Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable);
        return target != Key(table.Schema, table.Name) && all.ContainsKey(target) && !created.Contains(target);
    }
}
