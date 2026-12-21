using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Builds the CQL of one page of a table or view (ADR-MDA-035): <c>SELECT columns FROM ks.t [WHERE ... ] LIMIT n ALLOW FILTERING</c>.
/// CQL has no offset, so the page asks for <c>offset + size + 1</c> rows and the executor skips the first <c>offset</c> (the reserved
/// parameter). Filters (equals and comparisons) become bound parameters; CQL cannot sort by an arbitrary column, so a sort is refused.
/// </summary>
internal sealed class CassandraBrowseProvider : IDataBrowseProvider
{
    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CassandraObjectId.TryParseRelation(query.ObjectId, out _, out var keyspace, out var name))
        {
            return Error.Validation("browse.object_invalid", "Only tables and views can be browsed.");
        }

        if (query.Sort.Count > 0)
        {
            return Error.Unsupported("browse.sort_unsupported", "CQL cannot sort by an arbitrary column; sorting is not supported.");
        }

        var known = query.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (query.Filters.Any(f => !known.Contains(f.Column)))
        {
            return Error.Validation("browse.column_unknown", "A filter names a column the table does not have.");
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var where = new List<string>();
        foreach (var (filter, index) in query.Filters.Select((f, i) => (f, i)))
        {
            var op = filter.Operator switch
            {
                BrowseOperator.Equals => "=",
                BrowseOperator.Less => "<",
                BrowseOperator.LessOrEqual => "<=",
                BrowseOperator.Greater => ">",
                BrowseOperator.GreaterOrEqual => ">=",
                _ => null,
            };
            if (op is null || filter.Value is null)
            {
                return Error.Unsupported("browse.filter_unsupported", "Only equals and comparisons with a value can be filtered in CQL.");
            }

            var parameter = "p" + index.ToString(CultureInfo.InvariantCulture);
            where.Add($"{Quote(filter.Column)} {op} :{parameter}");
            parameters[parameter] = filter.Value;
        }

        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", query.Columns.Select(c => Quote(c.Name)))
            .Append(" FROM ").Append(Quote(keyspace)).Append('.').Append(Quote(name));
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        text.Append(CultureInfo.InvariantCulture, $" LIMIT {(long)query.Offset + query.PageSize + 1}");
        if (where.Count > 0)
        {
            text.Append(" ALLOW FILTERING");
        }

        parameters[CassandraQueryExecutor.SkipParameter] = (long)query.Offset;
        return new DatabaseCommand(text.ToString(), parameters, null, true);
    }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) =>
        Error.Unsupported("cassandra.unsupported", "The Cassandra connector does not export.");

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
