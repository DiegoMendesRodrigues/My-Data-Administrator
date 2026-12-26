namespace MyDataAdministrator.Application.Contracts.Aggregation;

/// <summary>A calculation over a column (RF-MDA-037, ADR-MDA-075).</summary>
public enum AggregateFunction
{
    /// <summary>Values that are not null.</summary>
    Count,

    /// <summary>Different values, nulls apart.</summary>
    Distinct,

    /// <summary>Null values.</summary>
    Nulls,

    /// <summary>Sum of the values that are not null.</summary>
    Sum,

    /// <summary>Average of the values that are not null, with up to six decimals.</summary>
    Average,

    /// <summary>Smallest value.</summary>
    Min,

    /// <summary>Largest value.</summary>
    Max,
}

/// <summary>One calculation.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Function">What to calculate.</param>
public sealed record AggregateMeasure(string Column, AggregateFunction Function);

/// <summary>What to calculate and how to group.</summary>
/// <param name="GroupBy">Grouping columns, at most <see cref="AggregateLimits.MaxGroupColumns"/>.</param>
/// <param name="Measures">Calculations; with none, only the number of rows of each group.</param>
public sealed record AggregateSpec(IReadOnlyList<string> GroupBy, IReadOnlyList<AggregateMeasure> Measures);

/// <summary>Limits of the calculations.</summary>
public static class AggregateLimits
{
    /// <summary>Most grouping columns.</summary>
    public const int MaxGroupColumns = 3;

    /// <summary>Most groups shown; the rest is cut and said so.</summary>
    public const int MaxGroups = 10_000;

    /// <summary>Most different values kept in memory to count them, over all groups.</summary>
    public const int MaxDistinctValues = 1_000_000;

    /// <summary>Most calculations in one request.</summary>
    public const int MaxMeasures = 20;
}

/// <summary>Where a result column comes from.</summary>
public enum AggregateColumnRole
{
    /// <summary>A grouping column.</summary>
    Group,

    /// <summary>The number of rows of the group.</summary>
    Rows,

    /// <summary>A calculation.</summary>
    Measure,
}

/// <summary>One column of the result.</summary>
/// <param name="Role">Where it comes from.</param>
/// <param name="Column">Source column, empty for the number of rows.</param>
/// <param name="Function">Calculation of a measure.</param>
public sealed record AggregateColumn(AggregateColumnRole Role, string Column, AggregateFunction? Function);

/// <summary>A grouped result.</summary>
/// <param name="Columns">Columns, grouping first, then the number of rows and the calculations.</param>
/// <param name="Rows">One row per group.</param>
/// <param name="SourceRows">Rows that were calculated.</param>
/// <param name="Truncated">Whether there were more groups than <see cref="AggregateLimits.MaxGroups"/>.</param>
/// <param name="Approximate">Whether a sum or an average comes from floating point numbers.</param>
/// <param name="DistinctSkipped">Whether counting different values was given up for lack of memory.</param>
public sealed record AggregateResult(
    IReadOnlyList<AggregateColumn> Columns,
    IReadOnlyList<object?[]> Rows,
    long SourceRows,
    bool Truncated,
    bool Approximate,
    bool DistinctSkipped);

/// <summary>Calculation over rows already in memory (the loaded or selected rows of the grid).</summary>
/// <param name="Columns">Column names of the rows.</param>
/// <param name="Rows">Values as read.</param>
/// <param name="Spec">What to calculate.</param>
public sealed record RowsAggregateRequest(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, AggregateSpec Spec);

/// <summary>Calculation over a whole table, with the filters of the grid, done by the server.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Table or view.</param>
/// <param name="Filters">Filters of the grid.</param>
/// <param name="Spec">What to calculate.</param>
public sealed record TableAggregateRequest(
    Guid SessionId,
    string ObjectId,
    IReadOnlyList<Browsing.BrowseFilterDto> Filters,
    AggregateSpec Spec);

/// <summary>Calculation over every row of a query, which is run again and read row by row.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="Sql">One read statement.</param>
/// <param name="Spec">What to calculate.</param>
public sealed record QueryAggregateRequest(Guid SessionId, string Sql, AggregateSpec Spec);
