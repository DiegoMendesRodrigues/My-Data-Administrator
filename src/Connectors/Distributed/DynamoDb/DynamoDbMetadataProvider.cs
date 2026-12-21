using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Tables, their key attributes and indexes. DynamoDB has no schema beyond the key: the other attributes come from a sample of
/// <see cref="SampleSize"/> items (a PartiQL <c>SELECT</c> that reads at most that many, capacity <c>Partial</c>).
/// </summary>
internal sealed class DynamoDbMetadataProvider : IMetadataProvider
{
    /// <summary>Items read to infer the attributes of a table.</summary>
    internal const int SampleSize = 100;

    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not DynamoDbSession dynamo)
        {
            return DynamoDbErrors.SessionMismatch;
        }

        if (!dynamo.IsOpen)
        {
            return DynamoDbErrors.SessionClosed;
        }

        try
        {
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                objects = await ListTablesAsync(dynamo, cancellationToken).ConfigureAwait(false);
            }
            else if (DynamoDbObjectId.TryParseTable(query.ParentId, out var table))
            {
                objects = await DescribeAsync(dynamo, query.ParentId, table, query.Kind, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                return DynamoDbErrors.ObjectNotFound;
            }

            IEnumerable<DatabaseObject> result = objects;
            if (query.Kind is { } kind)
            {
                result = result.Where(o => o.Kind == kind);
            }

            if (!string.IsNullOrWhiteSpace(query.SearchText))
            {
                result = result.Where(o => o.Name.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase));
            }

            return Result<IReadOnlyList<DatabaseObject>>.Success([.. result]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DynamoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(DynamoDbErrors.Unsupported("create scripts"));

    private static async Task<List<DatabaseObject>> ListTablesAsync(DynamoDbSession session, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        string? last = null;
        do
        {
            var page = await session.Client.ListTablesAsync(new ListTablesRequest { ExclusiveStartTableName = last, Limit = 100 }, cancellationToken).ConfigureAwait(false);
            names.AddRange(page.TableNames);
            last = page.LastEvaluatedTableName;
        }
        while (!string.IsNullOrEmpty(last));

        return [.. names.Order(StringComparer.OrdinalIgnoreCase).Select(n => new DatabaseObject(
            DynamoDbObjectId.Table(n), n, DatabaseObjectKind.Table, null, null, null, null, null, null, NoProperties))];
    }

    private static async Task<List<DatabaseObject>> DescribeAsync(
        DynamoDbSession session, string parentId, string table, DatabaseObjectKind? kind, CancellationToken cancellationToken)
    {
        var description = (await session.Client.DescribeTableAsync(table, cancellationToken).ConfigureAwait(false)).Table;
        var objects = new List<DatabaseObject>();
        if (kind is null or DatabaseObjectKind.Column)
        {
            var keys = description.KeySchema.ToDictionary(k => k.AttributeName, k => k.KeyType.Value, StringComparer.Ordinal);
            var types = description.AttributeDefinitions.ToDictionary(a => a.AttributeName, a => a.AttributeType.Value, StringComparer.Ordinal);
            var names = description.KeySchema.Select(k => k.AttributeName).ToList();

            // The other attributes come from a sample; a table that cannot be read still lists its key.
            var sample = await SampleAsync(session, table, cancellationToken).ConfigureAwait(false);
            foreach (var column in sample)
            {
                if (!names.Contains(column.Name))
                {
                    names.Add(column.Name);
                    types[column.Name] = column.ProviderType;
                }
            }

            objects.AddRange(names.Select(n =>
            {
                var native = types.TryGetValue(n, out var t) ? DataTypeOf(t) : "string";
                return new DatabaseObject(
                    parentId + "/attribute/" + Uri.EscapeDataString(n), n, DatabaseObjectKind.Column, parentId, null, native, !keys.ContainsKey(n),

                    // Browsing pages by offset, so no attribute may be reported as the key (the use case would page by key).
                    false, native,
                    keys.TryGetValue(n, out var keyType) ? new Dictionary<string, string?> { ["key"] = keyType } : NoProperties);
            }));
        }

        if (kind is null or DatabaseObjectKind.Index)
        {
            objects.AddRange((description.GlobalSecondaryIndexes ?? []).Select(i => Index(parentId, i.IndexName, "global", i.KeySchema)));
            objects.AddRange((description.LocalSecondaryIndexes ?? []).Select(i => Index(parentId, i.IndexName, "local", i.KeySchema)));
        }

        return objects;
    }

    private static DatabaseObject Index(string parentId, string name, string scope, List<KeySchemaElement> keys) => new(
        parentId + "/index/" + Uri.EscapeDataString(name), name, DatabaseObjectKind.Index, parentId, null, null, null, null, null,
        new Dictionary<string, string?> { ["scope"] = scope, ["keys"] = string.Join(", ", keys.Select(k => k.AttributeName)) });

    private static async Task<List<ColumnDefinition>> SampleAsync(DynamoDbSession session, string table, CancellationToken cancellationToken)
    {
        try
        {
            var response = await session.Client.ExecuteStatementAsync(
                new ExecuteStatementRequest { Statement = "SELECT * FROM " + DynamoDbObjectId.Quote(table), Limit = SampleSize }, cancellationToken).ConfigureAwait(false);
            return DynamoDbQueryExecutor.ColumnsOf(response.Items);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            return [];
        }
    }

    /// <summary>The friendly type name the grid and the filters understand (DynamoDB letter codes in, names out).</summary>
    internal static string DataTypeOf(string type) => type switch
    {
        "S" or "SS" => "string",
        "N" or "NS" => "decimal",
        "BOOL" => "bool",
        "B" or "BS" => "binary",
        "L" or "M" => "json",
        "mixed" or "null" => "string",
        _ => type,
    };
}
