using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Aggregation;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Data;

/// <summary>The calculations over rows (RF-MDA-037, ADR-MDA-075).</summary>
internal sealed class RowAggregatorFactory : IRowAggregatorFactory
{
    internal static Error Overflow { get; } =
        Error.Validation("aggregate.overflow", "A sum is too large to be shown exactly.");

    internal static Error NotNumeric { get; } =
        Error.Validation("aggregate.not_numeric", "Sum and average need a column of numbers.");

    internal static Error NotComparable { get; } =
        Error.Validation("aggregate.not_comparable", "The values of this column cannot be ordered among themselves.");

    private static Error Invalid { get; } =
        Error.Validation("aggregate.request_invalid", "The calculation is not valid.");

    public Result<IRowAggregator> Create(IReadOnlyList<string> columns, AggregateSpec spec)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (!IsValid(spec))
        {
            return Invalid;
        }

        int IndexOf(string name)
        {
            var found = -1;
            for (var i = 0; i < columns.Count; i++)
            {
                if (string.Equals(columns[i], name, StringComparison.Ordinal))
                {
                    if (found >= 0)
                    {
                        return -2;
                    }

                    found = i;
                }
            }

            return found;
        }

        var groups = spec.GroupBy.Select(IndexOf).ToArray();
        var measures = spec.Measures.Select(m => IndexOf(m.Column)).ToArray();
        if (groups.Concat(measures).Any(i => i == -2))
        {
            return Error.Validation("aggregate.column_ambiguous", "Two columns have this name.");
        }

        return groups.Concat(measures).Any(i => i < 0)
            ? Error.Validation("browse.column_unknown", "The calculation names a column the rows do not have.")
            : Result<IRowAggregator>.Success(new RowAggregator(spec, groups, measures));
    }

    public Result<AggregateResult> FromServer(AggregateSpec spec, IReadOnlyList<object?[]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (!IsValid(spec))
        {
            return Invalid;
        }

        var approximate = false;
        var truncated = rows.Count > AggregateLimits.MaxGroups;
        var output = new List<object?[]>(Math.Min(rows.Count, AggregateLimits.MaxGroups));
        long total = 0;
        try
        {
            foreach (var row in rows.Take(AggregateLimits.MaxGroups))
            {
                var result = new object?[spec.GroupBy.Count + 1 + spec.Measures.Count];
                Array.Copy(row, result, spec.GroupBy.Count);
                var read = spec.GroupBy.Count;
                var count = Count(row[read++]);
                result[spec.GroupBy.Count] = count;
                total += count;
                for (var i = 0; i < spec.Measures.Count; i++)
                {
                    var at = spec.GroupBy.Count + 1 + i;
                    var value = row[read++] is var cell && cell is not DBNull ? cell : null;
                    switch (spec.Measures[i].Function)
                    {
                        case AggregateFunction.Count or AggregateFunction.Distinct:
                            result[at] = Count(value);
                            break;
                        case AggregateFunction.Nulls:
                            result[at] = count - Count(value);
                            break;
                        case AggregateFunction.Sum:
                            result[at] = Number(value, ref approximate);
                            break;
                        case AggregateFunction.Average:
                            var summed = Number(value, ref approximate);
                            var values = Count(row[read++]);
                            result[at] = summed switch
                            {
                                decimal exact when values > 0 => AggregateValues.Average(exact, values),
                                double real when values > 0 => real / values,
                                _ => null,
                            };
                            break;
                        default:
                            result[at] = value;
                            break;
                    }
                }

                output.Add(result);
            }
        }
        catch (OverflowException)
        {
            return Overflow;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException)
        {
            return NotNumeric;
        }

        return new AggregateResult(Columns(spec), output, total, truncated, approximate, DistinctSkipped: false);
    }

    internal static IReadOnlyList<AggregateColumn> Columns(AggregateSpec spec) =>
    [
        .. spec.GroupBy.Select(c => new AggregateColumn(AggregateColumnRole.Group, c, null)),
        new AggregateColumn(AggregateColumnRole.Rows, string.Empty, null),
        .. spec.Measures.Select(m => new AggregateColumn(AggregateColumnRole.Measure, m.Column, m.Function)),
    ];

    private static long Count(object? value) => value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static object? Number(object? value, ref bool approximate)
    {
        if (value is null)
        {
            return null;
        }

        if (!AggregateValues.TryNumber(value, out var exact, out var real, out var isApproximate))
        {
            throw new InvalidCastException("The sum of the server is not a number.");
        }

        if (!isApproximate)
        {
            return AggregateValues.Trim(exact);
        }

        approximate = true;
        return double.IsFinite(real) ? real : throw new OverflowException();
    }

    private static bool IsValid(AggregateSpec? spec) =>
        spec is not null
        && spec.GroupBy.Count <= AggregateLimits.MaxGroupColumns
        && spec.GroupBy.Distinct(StringComparer.Ordinal).Count() == spec.GroupBy.Count
        && spec.Measures.Count <= AggregateLimits.MaxMeasures
        && spec.Measures.All(m => Enum.IsDefined(m.Function));
}
