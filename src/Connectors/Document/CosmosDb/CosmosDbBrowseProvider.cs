using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Builds the SQL of one page of a container (ADR-MDA-038): <c>SELECT c["a"], c["b"] FROM c WHERE ... ORDER BY ... OFFSET n LIMIT m</c>
/// with the container in the reserved parameter. Values travel as named parameters; property names are quoted as <c>c["name"]</c>.
/// Sorting needs an index on the property (the account says so otherwise). A filter on the partition key is cheap; the others may fan out.
/// </summary>
internal sealed class CosmosDbBrowseProvider : IDataBrowseProvider
{
    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CosmosDbObjectId.TryParseContainer(query.ObjectId, out _, out var container))
        {
            return Error.Validation("browse.object_invalid", "Only containers can be browsed.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)) || query.Sort.Any(s => !known.Contains(s.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter or sort names a property the container does not have.");
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { [CosmosDbQueryExecutor.ContainerParameter] = container };
        var where = new List<string>();
        foreach (var (filter, index) in query.Filters.Select((f, i) => (f, i)))
        {
            var property = CosmosDbObjectId.Property(filter.Column);
            var name = "p" + index.ToString(CultureInfo.InvariantCulture);
            string? condition = filter.Operator switch
            {
                BrowseOperator.IsNull => $"(IS_NULL({property}) OR NOT IS_DEFINED({property}))",
                BrowseOperator.IsNotNull => $"(IS_DEFINED({property}) AND NOT IS_NULL({property}))",
                BrowseOperator.Equals => $"{property} = @{name}",
                BrowseOperator.NotEquals => $"{property} != @{name}",
                BrowseOperator.Less => $"{property} < @{name}",
                BrowseOperator.LessOrEqual => $"{property} <= @{name}",
                BrowseOperator.Greater => $"{property} > @{name}",
                BrowseOperator.GreaterOrEqual => $"{property} >= @{name}",
                BrowseOperator.Contains => $"CONTAINS({property}, @{name}, true)",
                BrowseOperator.StartsWith => $"STARTSWITH({property}, @{name}, true)",
                _ => null,
            };
            if (condition is null || (filter.Value is null && filter.Operator is not (BrowseOperator.IsNull or BrowseOperator.IsNotNull)))
            {
                return Error.Unsupported("browse.filter_unsupported", "This filter is not supported by the Cosmos DB connector.");
            }

            where.Add(condition);
            if (filter.Operator is not (BrowseOperator.IsNull or BrowseOperator.IsNotNull))
            {
                parameters[name] = filter.Value is DateTime or DateTimeOffset ? Convert.ToString(filter.Value, CultureInfo.InvariantCulture) : filter.Value;
            }
        }

        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", query.Columns.Select(c => CosmosDbObjectId.Property(c.Name)))
            .Append(" FROM c");
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        if (query.Sort.Count > 0)
        {
            text.Append(" ORDER BY ").AppendJoin(", ", query.Sort.Select(s => CosmosDbObjectId.Property(s.Column) + (s.Descending ? " DESC" : " ASC")));
        }

        text.Append(CultureInfo.InvariantCulture, $" OFFSET {query.Offset} LIMIT {query.PageSize + 1}");
        return new DatabaseCommand(text.ToString(), parameters, null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("cosmosdb.unsupported", "The Cosmos DB connector does not export.");
}
