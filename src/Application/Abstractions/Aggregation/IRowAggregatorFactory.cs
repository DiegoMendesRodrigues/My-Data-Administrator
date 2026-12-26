using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Aggregation;

/// <summary>Groups and calculates rows in memory, with the same rules as the server side (RF-MDA-037, ADR-MDA-075). Pure: no I/O.</summary>
public interface IRowAggregatorFactory
{
    /// <summary>Creates the calculation over rows with these columns.</summary>
    Result<IRowAggregator> Create(IReadOnlyList<string> columns, AggregateSpec spec);

    /// <summary>
    /// Builds the result from the rows of a server's <c>GROUP BY</c>, laid out as
    /// <see cref="Connectors.DataAggregateQuery"/> describes: it converts the numbers, works out the nulls and the averages and
    /// cuts the groups past the limit.
    /// </summary>
    Result<AggregateResult> FromServer(AggregateSpec spec, IReadOnlyList<object?[]> rows);
}

/// <summary>One calculation in progress.</summary>
public interface IRowAggregator
{
    /// <summary>Takes one row; the values are read at once, so the array may be reused. False when the calculation failed.</summary>
    bool Add(IReadOnlyList<object?> row);

    /// <summary>The result, or why there is none: never a partial value.</summary>
    Result<AggregateResult> Complete();
}
