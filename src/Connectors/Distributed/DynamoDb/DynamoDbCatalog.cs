using System.Globalization;
using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>Table details of DynamoDB (ADR-MDA-071).</summary>
internal static class DynamoDbCatalog
{
    private const int MaxTables = 200;

    public static ReadOnlyCatalogProvider Build() => new(
        DynamoDbErrors.From,
        new ReadOnlyCatalogFolder(CatalogFolderKind.Containers, CatalogGroup.Database, TablesAsync));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> TablesAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not DynamoDbSession dynamo)
        {
            return DynamoDbErrors.SessionMismatch;
        }

        var names = new List<string>();
        string? last = null;
        do
        {
            var page = await dynamo.Client.ListTablesAsync(new ListTablesRequest { ExclusiveStartTableName = last }, cancellationToken).ConfigureAwait(false);
            names.AddRange(page.TableNames ?? []);
            last = page.LastEvaluatedTableName;
        }
        while (!string.IsNullOrEmpty(last) && names.Count < MaxTables);

        var tables = new List<CatalogItem>();
        foreach (var name in names.Take(MaxTables))
        {
            var table = (await dynamo.Client.DescribeTableAsync(name, cancellationToken).ConfigureAwait(false)).Table;
            tables.Add(Item(
                ("name", name),
                ("state", table.TableStatus?.Value),
                ("items", Convert.ToString(table.ItemCount, CultureInfo.InvariantCulture)),
                ("size", Convert.ToString(table.TableSizeBytes, CultureInfo.InvariantCulture)),
                ("keys", string.Join(", ", (table.KeySchema ?? []).Select(k => k.AttributeName + " " + k.KeyType))),
                ("billing", table.BillingModeSummary?.BillingMode?.Value)));
        }

        return tables;
    }
}
