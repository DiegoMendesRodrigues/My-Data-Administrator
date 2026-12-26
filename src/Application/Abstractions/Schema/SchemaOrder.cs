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
        var all = tables.ToDictionary(t => Key(t.Schema, t.Name), StringComparer.Ordinal);
        var pending = tables.OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
        var created = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(SchemaTable, IReadOnlySet<SchemaForeignKey>)>();
        while (pending.Count > 0)
        {
            bool Waits(SchemaTable t, SchemaForeignKey f) => IsPending(t, f, all, created) && satisfied?.Invoke(t, f) != true;
            int Missing(SchemaTable t) => t.ForeignKeys.Count(f => Waits(t, f));

            var next = pending.FirstOrDefault(t => Missing(t) == 0)
                ?? pending.OrderBy(t => t.ForeignKeys.Count(f => Waits(t, f) && !IsOptional(t, f))).ThenBy(Missing).First();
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
