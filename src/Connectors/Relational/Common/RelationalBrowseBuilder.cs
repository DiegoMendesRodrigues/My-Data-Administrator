using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>How a SQL dialect writes the pieces of a browse command.</summary>
/// <param name="Quote">Quotes one identifier.</param>
/// <param name="ParameterPrefix">Prefix of parameter names in the command text (the parameter dictionary has none).</param>
/// <param name="TextType">Type name used to cast a column to text.</param>
/// <param name="OffsetFetch">Whether paging is <c>OFFSET ... FETCH</c> (needs <c>ORDER BY</c>) instead of <c>LIMIT ... OFFSET</c>.</param>
/// <param name="EscapeBrackets">Whether <c>[</c> is a pattern character of <c>LIKE</c> (SQL Server).</param>
/// <param name="BackslashEscapes">Whether a backslash inside a string literal escapes the next character (MySQL, MariaDB).</param>
/// <param name="StringPrefix">Prefix of string literals (<c>N</c> in SQL Server, so that Unicode survives).</param>
/// <param name="BooleanAsInteger">Whether booleans are written as 1 and 0.</param>
/// <param name="Bytes">How binary values are written as literals.</param>
/// <param name="OffsetInDateTime">Whether date and time literals may carry a UTC offset.</param>
/// <param name="MaxInsertParameters">Most parameters one multi-row INSERT may carry (SQL Server allows 2,100).</param>
/// <param name="MaxInsertRows">Most rows one multi-row INSERT may carry (SQL Server allows 1,000; Oracle has no multi-row <c>VALUES</c>, so 1).</param>
/// <param name="UnorderedKey">What to order by when there is no key and no sort, only to make paging legal.</param>
/// <param name="TypedDateLiterals">Whether date and time literals carry their type (<c>DATE '...'</c>, <c>TIMESTAMP '...'</c>), as Oracle needs.</param>
/// <param name="IntegerSumType">Type whole numbers are cast to before being summed, where the sum would keep the small type of the column.</param>
/// <param name="CountFunction">Function that counts rows (<c>COUNT_BIG</c> in SQL Server).</param>
/// <param name="CastBeforeLower">Whether text is cast before <c>LOWER</c> in the data search (SQL Server: <c>LOWER</c> refuses <c>text</c>).</param>
/// <param name="TypedPatternType">Type the search pattern is cast to, where a bare parameter inside <c>LOWER</c> has no type.</param>
/// <param name="Positional">Whether parameters are <c>?</c> and paging is done by the executor (ODBC).</param>
public sealed record BrowseDialect(
    Func<string, string> Quote,
    string ParameterPrefix,
    string TextType,
    bool OffsetFetch,
    bool EscapeBrackets,
    bool BackslashEscapes = false,
    string StringPrefix = "",
    bool BooleanAsInteger = false,
    BytesLiteralStyle Bytes = BytesLiteralStyle.XQuote,
    bool OffsetInDateTime = true,
    int MaxInsertParameters = 30_000,
    int MaxInsertRows = 1_000,
    string UnorderedKey = "(SELECT NULL)",
    bool TypedDateLiterals = false,
    string? IntegerSumType = null,
    string CountFunction = "COUNT",
    bool CastBeforeLower = false,
    string? TypedPatternType = null,
    bool Positional = false)
{
    /// <summary>
    /// A database reached by ODBC, whose dialect is not known: ANSI quoting, <c>?</c> parameters in the order of the text and no
    /// paging clause (the executor skips and cuts the rows).
    /// </summary>
    public static BrowseDialect Odbc { get; } = new(SqlIdentifier.DoubleQuoted, "?", "VARCHAR(4000)", false, false, BooleanAsInteger: true, MaxInsertRows: 1, Positional: true);

    /// <summary>SQLite.</summary>
    public static BrowseDialect Sqlite { get; } = new(SqlIdentifier.DoubleQuoted, "@", "TEXT", false, false, BooleanAsInteger: true);

    /// <summary>PostgreSQL.</summary>
    public static BrowseDialect PostgreSql { get; } = new(SqlIdentifier.DoubleQuoted, "@", "text", false, false, Bytes: BytesLiteralStyle.PostgresBytea);

    /// <summary>DuckDB, whose driver binds <c>$name</c>.</summary>
    public static BrowseDialect DuckDb { get; } = new(SqlIdentifier.DoubleQuoted, "$", "VARCHAR", false, false, Bytes: BytesLiteralStyle.DuckDbBlob);

    /// <summary>SQL Server.</summary>
    public static BrowseDialect SqlServer { get; } = new(SqlIdentifier.Bracketed, "@", "nvarchar(max)", true, true, StringPrefix: "N", BooleanAsInteger: true, Bytes: BytesLiteralStyle.Hex0x, MaxInsertParameters: 2_000, IntegerSumType: "decimal(38,0)", CountFunction: "COUNT_BIG", CastBeforeLower: true);

    /// <summary>MySQL and MariaDB.</summary>
    public static BrowseDialect MySql { get; } = new(SqlIdentifier.Backticked, "@", "CHAR", false, false, BackslashEscapes: true, OffsetInDateTime: false);

    /// <summary>Oracle 12c or later: <c>OFFSET ... FETCH</c>, <c>:name</c> parameters, no multi-row INSERT before 23ai.</summary>
    public static BrowseDialect Oracle { get; } = new(
        SqlIdentifier.DoubleQuoted, ":", "VARCHAR2(4000)", true, false, BooleanAsInteger: true, Bytes: BytesLiteralStyle.OracleRaw,
        MaxInsertParameters: 30_000, MaxInsertRows: 1, UnorderedKey: "1", TypedDateLiterals: true);

    /// <summary>Firebird 3 or later: <c>OFFSET ... FETCH</c>, <c>@name</c> parameters, no multi-row INSERT, no schemas.</summary>
    public static BrowseDialect Firebird { get; } = new(
        SqlIdentifier.DoubleQuoted, "@", "VARCHAR(8000)", true, false, OffsetInDateTime: false, MaxInsertParameters: 30_000, MaxInsertRows: 1,
        UnorderedKey: "1", TypedDateLiterals: true, TypedPatternType: "VARCHAR(2000)");

    /// <summary>Db2 LUW 11.1 or later: <c>OFFSET ... FETCH</c>, <c>@name</c> parameters, multi-row <c>VALUES</c>; booleans are <c>SMALLINT</c>.</summary>
    public static BrowseDialect Db2 { get; } = new(
        SqlIdentifier.DoubleQuoted, "@", "VARCHAR(4000)", true, false, BooleanAsInteger: true, OffsetInDateTime: false,
        MaxInsertParameters: 30_000, MaxInsertRows: 1_000, UnorderedKey: "1", TypedDateLiterals: true, IntegerSumType: "DECIMAL(31,0)", TypedPatternType: "VARCHAR(2000)");
}

/// <summary>How binary values are written as SQL literals.</summary>
public enum BytesLiteralStyle
{
    /// <summary><c>X'0A0B'</c> (SQLite, MySQL, MariaDB).</summary>
    XQuote,

    /// <summary><c>0x0A0B</c> (SQL Server).</summary>
    Hex0x,

    /// <summary><c>'\x0A0B'::bytea</c> (PostgreSQL).</summary>
    PostgresBytea,

    /// <summary><c>'\x0A0B'::BLOB</c> (DuckDB).</summary>
    DuckDbBlob,

    /// <summary><c>HEXTORAW('0A0B')</c> (Oracle).</summary>
    OracleRaw,
}

/// <summary>
/// The browse command of the relational connectors. The object name comes from a connector object ID (never from
/// user text) and every value travels as a parameter; column names must be in the column list.
/// </summary>
public sealed class RelationalBrowseBuilder(BrowseDialect dialect) : IDataBrowseProvider
{
    private const char LikeEscape = '!';

    /// <summary>Largest page the builder accepts.</summary>
    public const int MaxPageSize = 10_000;

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query) => Build(query, all: false);

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query) => Build(query, all: true);

    private Result<DatabaseCommand> Build(DataPageQuery query, bool all)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!RelationalObjectId.TryParse(query.ObjectId, out var id)
            || id.Kind is not (DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView))
        {
            return Error.Validation("browse.object_invalid", "Only tables and views can be opened as data.");
        }

        if (query.Columns.Count == 0 || (!all && (query.PageSize is < 1 or > MaxPageSize || query.Offset < 0)))
        {
            return Error.Validation("browse.page_invalid", "The page request is not valid.");
        }

        var known = query.Columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
        var parameters = new Dictionary<string, object?>();
        var where = new List<string>();

        foreach (var filter in query.Filters)
        {
            if (!known.TryGetValue(filter.Column, out var column))
            {
                return Error.Validation("browse.column_unknown", "A filter names a column the object does not have.");
            }

            var clause = FilterClause(column, filter, parameters);
            if (clause.IsFailure)
            {
                return clause.Error!;
            }

            where.Add(clause.Value);
        }

        var primaryKey = query.Columns.Where(c => c.IsPrimaryKey).ToList();
        var orderBy = new List<string>();
        var keyset = query.Sort.Count == 0 && primaryKey.Count > 0;
        if (all)
        {
            query = query with { AfterKey = null, Offset = 0 };
        }

        if (keyset)
        {
            orderBy.AddRange(primaryKey.Select(c => dialect.Quote(c.Name)));
            if (query.AfterKey is { } after)
            {
                if (after.Count != primaryKey.Count)
                {
                    return Error.Validation("browse.page_invalid", "The page key does not match the primary key.");
                }

                where.Add(KeysetClause(primaryKey, after, parameters));
            }
        }
        else
        {
            if (query.AfterKey is not null)
            {
                return Error.Validation("browse.page_invalid", "Keyset paging needs the primary key order.");
            }

            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sort in query.Sort)
            {
                if (!known.ContainsKey(sort.Column) || !used.Add(sort.Column))
                {
                    return Error.Validation("browse.column_unknown", "A sort names a column the object does not have, or names it twice.");
                }

                orderBy.Add(dialect.Quote(sort.Column) + (sort.Descending ? " DESC" : " ASC"));
            }

            // The primary key breaks ties so that the pages never repeat or skip a row.
            orderBy.AddRange(primaryKey.Where(c => !used.Contains(c.Name)).Select(c => dialect.Quote(c.Name)));
        }

        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", query.Columns.Select(c => dialect.Quote(c.Name)))
            .Append(" FROM ")
            .AppendJoin(".", id.Parts.Select(dialect.Quote));
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        var fetch = query.PageSize + 1;
        var offset = keyset ? 0 : query.Offset;
        if (all)
        {
            if (orderBy.Count > 0)
            {
                text.Append(" ORDER BY ").AppendJoin(", ", orderBy);
            }
        }
        else if (dialect.Positional)
        {
            if (orderBy.Count > 0)
            {
                text.Append(" ORDER BY ").AppendJoin(", ", orderBy);
            }

            return new DatabaseCommand(text.ToString(), parameters, null, IsReadOnlyIntent: true) { SkipRows = offset, MaxRows = fetch };
        }
        else if (dialect.OffsetFetch)
        {
            text.Append(" ORDER BY ").Append(orderBy.Count > 0 ? string.Join(", ", orderBy) : dialect.UnorderedKey);
            text.Append(CultureInfo.InvariantCulture, $" OFFSET {offset} ROWS FETCH NEXT {fetch} ROWS ONLY");
        }
        else
        {
            if (orderBy.Count > 0)
            {
                text.Append(" ORDER BY ").AppendJoin(", ", orderBy);
            }

            text.Append(CultureInfo.InvariantCulture, $" LIMIT {fetch}");
            if (offset > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $" OFFSET {offset}");
            }
        }

        return new DatabaseCommand(text.ToString(), parameters, null, IsReadOnlyIntent: true);
    }

    /// <inheritdoc />
    public int MaxKeysPerRead(int keyColumns) => Math.Clamp(dialect.MaxInsertParameters / Math.Max(1, keyColumns), 1, 500);

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildRowsByKeyCommand(DataKeyQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!RelationalObjectId.TryParse(query.ObjectId, out var id) || id.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("browse.object_invalid", "Only tables can be read by key.");
        }

        if (dialect.Positional)
        {
            return Error.Unsupported("browse.unsupported", "This database is only read page by page.");
        }

        if (query.Columns.Count == 0 || query.KeyColumns.Count == 0 || query.Keys.Count == 0
            || query.Keys.Count > MaxKeysPerRead(query.KeyColumns.Count) || query.Keys.Any(k => k.Count != query.KeyColumns.Count))
        {
            return Error.Validation("browse.page_invalid", "The request by key is not valid.");
        }

        var parameters = new Dictionary<string, object?>();
        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", query.Columns.Select(dialect.Quote))
            .Append(" FROM ")
            .AppendJoin(".", id.Parts.Select(dialect.Quote))
            .Append(" WHERE ");
        if (query.KeyColumns.Count == 1)
        {
            text.Append(dialect.Quote(query.KeyColumns[0])).Append(" IN (")
                .AppendJoin(", ", query.Keys.Select(k => Parameter(parameters, k[0])).ToList())
                .Append(')');
        }
        else
        {
            var alternatives = query.Keys.Select(key =>
                "(" + string.Join(" AND ", query.KeyColumns.Select((c, i) => $"{dialect.Quote(c)} = {Parameter(parameters, key[i])}").ToList()) + ")").ToList();
            text.AppendJoin(" OR ", alternatives);
        }

        return new DatabaseCommand(text.ToString(), parameters, null, IsReadOnlyIntent: true);
    }

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildSearchCommand(DataSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!RelationalObjectId.TryParse(query.ObjectId, out var id) || id.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("browse.object_invalid", "Only tables can be searched.");
        }

        if (dialect.Positional)
        {
            return Error.Unsupported("browse.unsupported", "This database cannot be searched.");
        }

        var known = query.Columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
        if (query.SearchColumns.Count == 0 || query.Term.Length == 0 || query.Limit is < 1 or > MaxPageSize
            || query.SearchColumns.Concat(query.KeyColumns).Any(c => !known.ContainsKey(c))
            || query.SearchColumns.Any(c => known[c].Kind == BrowseValueKind.Binary))
        {
            return Error.Validation("browse.page_invalid", "The search request is not valid.");
        }

        var parameters = new Dictionary<string, object?>();
        var pattern = "%" + EscapeLike(query.Term) + "%";

        // Columns of another kind are compared as text. Case is ignored on both sides by the server (ADR-MDA-083).
        string Match(string column)
        {
            var quoted = dialect.Quote(column);
            var text = known[column].Kind == BrowseValueKind.Text && !dialect.CastBeforeLower ? quoted : TextOf(quoted);
            var value = Parameter(parameters, pattern);
            if (dialect.TypedPatternType is { } type)
            {
                value = $"CAST({value} AS {type})";
            }

            return $"LOWER({text}) LIKE LOWER({value}) ESCAPE '{LikeEscape}'";
        }

        var selected = query.KeyColumns.Concat(query.SearchColumns).Distinct(StringComparer.Ordinal).Select(dialect.Quote);
        var flags = query.SearchColumns.Select((c, i) =>
            $"CASE WHEN {Match(c)} THEN 1 ELSE 0 END AS {dialect.Quote("mda_m" + i.ToString(CultureInfo.InvariantCulture))}").ToList();
        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", selected.Concat(flags))
            .Append(" FROM ")
            .AppendJoin(".", id.Parts.Select(dialect.Quote))
            .Append(" WHERE ")
            .AppendJoin(" OR ", query.SearchColumns.Select(Match));
        var fetch = query.Limit + 1;
        if (!dialect.OffsetFetch)
        {
            text.Append(CultureInfo.InvariantCulture, $" LIMIT {fetch}");
        }
        else if (dialect.UnorderedKey == "1")
        {
            // Ordering by the first column would cost a sort, and fails on a large object.
            text.Append(CultureInfo.InvariantCulture, $" FETCH FIRST {fetch} ROWS ONLY");
        }
        else
        {
            text.Append(CultureInfo.InvariantCulture, $" ORDER BY {dialect.UnorderedKey} OFFSET 0 ROWS FETCH NEXT {fetch} ROWS ONLY");
        }

        return new DatabaseCommand(text.ToString(), parameters, null, IsReadOnlyIntent: true);
    }

    /// <inheritdoc />
    public bool SupportsAggregation => !dialect.Positional;

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildAggregateCommand(DataAggregateQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!RelationalObjectId.TryParse(query.ObjectId, out var id)
            || id.Kind is not (DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView))
        {
            return Error.Validation("browse.object_invalid", "Only tables and views can be calculated.");
        }

        var known = query.Columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
        if (query.MaxGroups < 1 || query.Spec.GroupBy.Count > AggregateLimits.MaxGroupColumns || query.Spec.Measures.Count > AggregateLimits.MaxMeasures
            || query.Spec.GroupBy.Concat(query.Spec.Measures.Select(m => m.Column)).Any(c => !known.ContainsKey(c))
            || query.Filters.Any(f => !known.ContainsKey(f.Column)))
        {
            return Error.Validation("browse.column_unknown", "The calculation names a column the object does not have.");
        }

        var parameters = new Dictionary<string, object?>();
        var where = new List<string>();
        foreach (var filter in query.Filters)
        {
            var clause = FilterClause(known[filter.Column], filter, parameters);
            if (clause.IsFailure)
            {
                return clause.Error!;
            }

            where.Add(clause.Value);
        }

        var groups = query.Spec.GroupBy.Select(dialect.Quote).ToList();
        var selected = new List<string>(groups);
        string Add(string expression) =>
            $"{expression} AS {dialect.Quote("mda_a" + selected.Count.ToString(CultureInfo.InvariantCulture))}";
        selected.Add(Add($"{dialect.CountFunction}(*)"));
        foreach (var measure in query.Spec.Measures)
        {
            var column = dialect.Quote(measure.Column);
            var summed = known[measure.Column].Kind == BrowseValueKind.Integer && dialect.IntegerSumType is { } wide
                ? $"CAST({column} AS {wide})"
                : column;
            switch (measure.Function)
            {
                case AggregateFunction.Count or AggregateFunction.Nulls:
                    selected.Add(Add($"{dialect.CountFunction}({column})"));
                    break;
                case AggregateFunction.Distinct:
                    selected.Add(Add($"{dialect.CountFunction}(DISTINCT {column})"));
                    break;
                case AggregateFunction.Sum:
                    selected.Add(Add($"SUM({summed})"));
                    break;
                case AggregateFunction.Average:
                    // The average is worked out from the sum and the count: AVG truncates whole numbers in some dialects.
                    selected.Add(Add($"SUM({summed})"));
                    selected.Add(Add($"{dialect.CountFunction}({column})"));
                    break;
                case AggregateFunction.Min:
                    selected.Add(Add($"MIN({column})"));
                    break;
                case AggregateFunction.Max:
                    selected.Add(Add($"MAX({column})"));
                    break;
                default:
                    return Error.Validation("aggregate.request_invalid", "The calculation is not known.");
            }
        }

        var text = new StringBuilder("SELECT ")
            .AppendJoin(", ", selected)
            .Append(" FROM ")
            .AppendJoin(".", id.Parts.Select(dialect.Quote));
        if (where.Count > 0)
        {
            text.Append(" WHERE ").AppendJoin(" AND ", where);
        }

        if (groups.Count > 0)
        {
            text.Append(" GROUP BY ").AppendJoin(", ", groups).Append(" ORDER BY ").AppendJoin(", ", groups);
            var fetch = query.MaxGroups + 1;
            text.Append(dialect.OffsetFetch
                ? string.Create(CultureInfo.InvariantCulture, $" OFFSET 0 ROWS FETCH NEXT {fetch} ROWS ONLY")
                : string.Create(CultureInfo.InvariantCulture, $" LIMIT {fetch}"));
        }

        return new DatabaseCommand(text.ToString(), parameters, null, IsReadOnlyIntent: true);
    }

    private Result<string> FilterClause(BrowseColumn column, BrowseFilter filter, Dictionary<string, object?> parameters)
    {
        var quoted = dialect.Quote(column.Name);
        switch (filter.Operator)
        {
            case BrowseOperator.IsNull:
                return quoted + " IS NULL";
            case BrowseOperator.IsNotNull:
                return quoted + " IS NOT NULL";
        }

        if (column.Kind == BrowseValueKind.Binary || filter.Value is null)
        {
            return Error.Validation("browse.filter_value_invalid", "This column or operator needs a value of another kind.");
        }

        if (filter.Operator is BrowseOperator.Contains or BrowseOperator.StartsWith)
        {
            var pattern = EscapeLike(Convert.ToString(filter.Value, CultureInfo.InvariantCulture) ?? string.Empty);
            pattern = filter.Operator == BrowseOperator.Contains ? $"%{pattern}%" : $"{pattern}%";
            return $"{TextOf(quoted)} LIKE {Parameter(parameters, pattern)} ESCAPE '{LikeEscape}'";
        }

        var op = filter.Operator switch
        {
            BrowseOperator.Equals => "=",
            BrowseOperator.NotEquals => "<>",
            BrowseOperator.Less => "<",
            BrowseOperator.LessOrEqual => "<=",
            BrowseOperator.Greater => ">",
            _ => ">=",
        };

        // Columns of an unknown kind are compared as text, so that no type has to be guessed.
        return column.Kind == BrowseValueKind.Other
            ? $"{TextOf(quoted)} {op} {Parameter(parameters, Convert.ToString(filter.Value, CultureInfo.InvariantCulture))}"
            : $"{quoted} {op} {Parameter(parameters, filter.Value)}";
    }

    private string KeysetClause(List<BrowseColumn> key, IReadOnlyList<object?> after, Dictionary<string, object?> parameters)
    {
        // a > @k0 OR (a = @k0 AND b > @k1) ...: works in every dialect, which has no row comparison in common.
        var alternatives = new List<string>();
        for (var i = 0; i < key.Count; i++)
        {
            var parts = new List<string>();
            for (var j = 0; j < i; j++)
            {
                parts.Add($"{dialect.Quote(key[j].Name)} = {Parameter(parameters, after[j])}");
            }

            parts.Add($"{dialect.Quote(key[i].Name)} > {Parameter(parameters, after[i])}");
            alternatives.Add(parts.Count == 1 ? parts[0] : "(" + string.Join(" AND ", parts) + ")");
        }

        return alternatives.Count == 1 ? alternatives[0] : "(" + string.Join(" OR ", alternatives) + ")";
    }

    private string TextOf(string quoted) => $"CAST({quoted} AS {dialect.TextType})";

    private string Parameter(Dictionary<string, object?> parameters, object? value)
    {
        var name = "p" + parameters.Count.ToString(CultureInfo.InvariantCulture);
        parameters[name] = value;
        return dialect.Positional ? dialect.ParameterPrefix : dialect.ParameterPrefix + name;
    }

    private string EscapeLike(string value) => EscapeLike(value, dialect);

    /// <summary>The text with the wildcards of <c>LIKE</c> escaped by <c>!</c>.</summary>
    internal static string EscapeLike(string value, BrowseDialect dialect)
    {
        var builder = new StringBuilder(value.Length + 4);
        foreach (var ch in value)
        {
            if (ch is LikeEscape or '%' or '_' || (ch == '[' && dialect.EscapeBrackets))
            {
                builder.Append(LikeEscape);
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }
}
