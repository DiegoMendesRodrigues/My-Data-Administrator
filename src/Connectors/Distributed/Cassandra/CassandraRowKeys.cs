using System.Globalization;
using System.Text.Json.Nodes;
using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>Identifies each row of a result by its primary key, so that it can be opened for editing (ADR-MDA-101).</summary>
internal static class CassandraRowKeys
{
    /// <summary>Adds the row ids when the result is one table and has every column of its primary key.</summary>
    public static QueryExecutionResult Attach(
        CassandraSession session, CqlColumn[] columns, IReadOnlyList<IReadOnlyList<object?>> rows, QueryExecutionResult result)
    {
        if (columns.Length == 0 || result.ResultSets is not [var set]
            || columns[0].Keyspace is not { Length: > 0 } keyspace || columns[0].Table is not { Length: > 0 } name
            || session.Cluster.Metadata.GetTable(keyspace, name) is not { } table)
        {
            return result;
        }

        var keys = table.PartitionKeys.Select(c => c.Name).Concat(table.ClusteringKeys.Select(c => c.Item1.Name)).ToList();
        var positions = keys.Select(k => Array.FindIndex(columns, c => c.Name == k)).ToList();
        if (positions.Any(p => p < 0))
        {
            return result;
        }

        string?[] ids = [.. rows.Select(row => Id(keys, positions, row))];
        return result with { ResultSets = [set with { RowIds = ids }] };
    }

    /// <summary>The key as one JSON object in the form <c>fromJson</c> takes; <c>null</c> when a value has no such form.</summary>
    internal static string? Id(IReadOnlyList<string> keys, IReadOnlyList<int> positions, IReadOnlyList<object?> row)
    {
        var key = new JsonObject();
        for (var i = 0; i < keys.Count; i++)
        {
            JsonNode? value = row[positions[i]] switch
            {
                bool flag => JsonValue.Create(flag),
                sbyte or byte or short or ushort or int or uint or long => JsonValue.Create(Convert.ToInt64(row[positions[i]], CultureInfo.InvariantCulture)),
                float number => JsonValue.Create(number),
                double number => JsonValue.Create(number),
                decimal number => JsonValue.Create(number),
                string text => JsonValue.Create(text),
                Guid id => JsonValue.Create(id.ToString()),
                DateTimeOffset at => JsonValue.Create(at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fffZ", CultureInfo.InvariantCulture)),
                byte[] bytes => JsonValue.Create("0x" + Convert.ToHexStringLower(bytes)),
                _ => null,
            };
            if (value is null)
            {
                return null;
            }

            key[keys[i]] = value;
        }

        return key.ToJsonString();
    }
}
