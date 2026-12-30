using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Builds the PartiQL of one page of a table (ADR-MDA-037): <c>SELECT * FROM "t" [WHERE ...]</c>. PartiQL has neither <c>OFFSET</c> nor
/// <c>LIMIT</c>, so the page asks for the rows and the executor skips the first <c>offset</c> (the reserved parameter) and stops after the
/// page. Filters become positional <c>?</c> values. Sorting is refused: DynamoDB only orders by the sort key of a query.
/// A filter without the partition key is a scan, which reads (and bills) the whole table.
/// </summary>
internal sealed class DynamoDbBrowseProvider : IDataBrowseProvider
{
    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!DynamoDbObjectId.TryParseTable(query.ObjectId, out var table))
        {
            return Error.Validation("browse.object_invalid", "Only tables can be browsed.");
        }

        if (query.Sort.Count > 0)
        {
            return Error.Unsupported("browse.sort_unsupported", "DynamoDB only orders by the sort key of a query; sorting is not supported.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter names an attribute the table does not have.");
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var where = new List<string>();
        foreach (var (filter, index) in query.Filters.Select((f, i) => (f, i)))
        {
            var attribute = DynamoDbObjectId.Quote(filter.Column);
            var parameter = "p" + index.ToString(CultureInfo.InvariantCulture);
            string? condition = filter.Operator switch
            {
                BrowseOperator.IsNull => $"{attribute} IS NULL",
                BrowseOperator.IsNotNull => $"{attribute} IS NOT NULL",
                BrowseOperator.Equals => $"{attribute} = ?",
                BrowseOperator.NotEquals => $"{attribute} <> ?",
                BrowseOperator.Less => $"{attribute} < ?",
                BrowseOperator.LessOrEqual => $"{attribute} <= ?",
                BrowseOperator.Greater => $"{attribute} > ?",
                BrowseOperator.GreaterOrEqual => $"{attribute} >= ?",
                BrowseOperator.Contains => $"contains({attribute}, ?)",
                BrowseOperator.StartsWith => $"begins_with({attribute}, ?)",
                _ => null,
            };
            if (condition is null || (filter.Value is null && filter.Operator is not (BrowseOperator.IsNull or BrowseOperator.IsNotNull)))
            {
                return Error.Unsupported("browse.filter_unsupported", "This filter is not supported by the DynamoDB connector.");
            }

            where.Add(condition);
            if (filter.Operator is not (BrowseOperator.IsNull or BrowseOperator.IsNotNull))
            {
                parameters[parameter] = filter.Value;
            }
        }

        var text = new StringBuilder("SELECT * FROM ").Append(DynamoDbObjectId.Quote(table));
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        parameters[DynamoDbQueryExecutor.TableParameter] = table;
        parameters[DynamoDbQueryExecutor.SkipParameter] = (long)query.Offset;
        parameters[DynamoDbQueryExecutor.TakeParameter] = (long)query.PageSize + 1;
        return new DatabaseCommand(text.ToString(), parameters, null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("dynamodb.unsupported", "The DynamoDB connector does not export.");
}
