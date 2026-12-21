using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Builds the SQL++ of one page of a collection (ADR-MDA-036): <c>SELECT META(x).id AS _id, x.* FROM `b`.`s`.`c` AS x WHERE ... ORDER BY ... LIMIT n OFFSET m</c>.
/// Values travel as named parameters; field names are quoted with backticks and must be fields the page knows. The document key is the
/// <c>_id</c> column.
/// </summary>
internal sealed class CouchbaseBrowseProvider : IDataBrowseProvider
{
    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CouchbaseObjectId.TryParseCollection(query.ObjectId, out var bucket, out var scope, out var collection))
        {
            return Error.Validation("browse.object_invalid", "Only collections can be browsed.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)) || query.Sort.Any(s => !known.Contains(s.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter or sort names a field the collection does not have.");
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var where = new List<string>();
        foreach (var (filter, index) in query.Filters.Select((f, i) => (f, i)))
        {
            var field = Field(filter.Column);
            var name = "p" + index.ToString(CultureInfo.InvariantCulture);
            string? condition = filter.Operator switch
            {
                BrowseOperator.IsNull => $"{field} IS NULL",
                BrowseOperator.IsNotNull => $"{field} IS NOT NULL",
                BrowseOperator.Equals => $"{field} = ${name}",
                BrowseOperator.NotEquals => $"{field} != ${name}",
                BrowseOperator.Less => $"{field} < ${name}",
                BrowseOperator.LessOrEqual => $"{field} <= ${name}",
                BrowseOperator.Greater => $"{field} > ${name}",
                BrowseOperator.GreaterOrEqual => $"{field} >= ${name}",
                BrowseOperator.Contains => $"CONTAINS(LOWER(TOSTRING({field})), LOWER(${name}))",
                BrowseOperator.StartsWith => $"SUBSTR(LOWER(TOSTRING({field})), 0, LENGTH(${name})) = LOWER(${name})",
                _ => null,
            };
            if (condition is null)
            {
                return Error.Unsupported("browse.filter_unsupported", "This filter is not supported by the Couchbase connector.");
            }

            where.Add(condition);
            if (filter.Operator is not (BrowseOperator.IsNull or BrowseOperator.IsNotNull))
            {
                parameters[name] = filter.Value is DateTime or DateTimeOffset ? Convert.ToString(filter.Value, CultureInfo.InvariantCulture) : filter.Value;
            }
        }

        var text = new StringBuilder("SELECT META(x).id AS `_id`, x.* FROM ")
            .Append(CouchbaseObjectId.Keyspace(bucket, scope, collection)).Append(" AS x");
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        text.Append(" ORDER BY ");
        text.Append(query.Sort.Count == 0
            ? "META(x).id"
            : string.Join(", ", query.Sort.Select(s => Field(s.Column) + (s.Descending ? " DESC" : " ASC"))));
        text.Append(CultureInfo.InvariantCulture, $" LIMIT {query.PageSize + 1} OFFSET {query.Offset}");
        return new DatabaseCommand(text.ToString(), parameters, null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("couchbase.unsupported", "The Couchbase connector does not export.");

    private static string Field(string column) => column == "_id" ? "META(x).id" : "x." + CouchbaseObjectId.Quote(column);
}
