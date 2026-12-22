using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Turns documents into a table: one column per top-level field, in order of first appearance.</summary>
public static class DocumentTable
{
    /// <summary>Builds the columns and rows; a field whose values have different types is shown as text.</summary>
    /// <param name="documents">Documents read.</param>
    /// <param name="fields">Top-level fields of a document.</param>
    /// <param name="toClr">Value shown for a field; null when it has none.</param>
    /// <param name="typeName">Type name of a field as the server calls it.</param>
    /// <param name="firstField">Field shown first when it exists (the document id), or null.</param>
    public static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate<TDocument, TValue>(
        IReadOnlyCollection<TDocument> documents,
        Func<TDocument, IEnumerable<(string Name, TValue Value)>> fields,
        Func<TValue, object?> toClr,
        Func<TValue, string> typeName,
        string? firstField = null)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(toClr);
        ArgumentNullException.ThrowIfNull(typeName);
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            foreach (var (name, _) in fields(document))
            {
                if (seen.Add(name))
                {
                    names.Add(name);
                }
            }
        }

        if (firstField is not null && names.Remove(firstField))
        {
            names.Insert(0, firstField);
        }

        var index = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<object?>>(documents.Count);
        var types = new HashSet<Type>?[names.Count];
        var typeNames = new string?[names.Count];
        foreach (var document in documents)
        {
            var row = new object?[names.Count];
            foreach (var (name, field) in fields(document))
            {
                var i = index[name];
                var value = toClr(field);
                row[i] = value;
                if (value is not null)
                {
                    (types[i] ??= []).Add(value.GetType());
                    var type = typeName(field);
                    typeNames[i] = typeNames[i] is null || typeNames[i] == type ? type : "mixed";
                }
            }

            rows.Add(row);
        }

        var columns = new List<ColumnDefinition>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var single = types[i] is { Count: 1 } set ? set.First() : null;
            if (types[i] is { Count: > 1 })
            {
                foreach (var row in rows)
                {
                    ((object?[])row)[i] = row[i] is null ? null : Convert.ToString(row[i], CultureInfo.InvariantCulture);
                }
            }

            columns.Add(new ColumnDefinition(names[i], typeNames[i] ?? "null", single ?? typeof(string), true));
        }

        return (columns, rows);
    }
}
