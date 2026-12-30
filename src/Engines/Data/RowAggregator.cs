using MyDataAdministrator.Application.Abstractions.Aggregation;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Data;

/// <summary>Groups rows as they arrive; keeps one accumulator per group and calculation, never the rows.</summary>
internal sealed class RowAggregator(AggregateSpec spec, int[] groupColumns, int[] measureColumns) : IRowAggregator
{
    private readonly Dictionary<object?[], Group> _groups = new(KeyComparer.Instance);
    private Error? _failure;
    private long _rows;
    private long _distinctKept;
    private bool _truncated;
    private bool _distinctSkipped;

    // Tests lower the limits instead of building millions of rows.
    internal int MaxGroups { get; init; } = AggregateLimits.MaxGroups;

    internal int MaxDistinct { get; init; } = AggregateLimits.MaxDistinctValues;

    public bool Add(IReadOnlyList<object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_failure is not null)
        {
            return false;
        }

        _rows++;
        var key = KeyOf(row);
        if (!_groups.TryGetValue(key, out var group))
        {
            if (_groups.Count >= MaxGroups)
            {
                _truncated = true;
                return true;
            }

            group = new Group(ShownKeyOf(row), spec.Measures.Count);
            _groups.Add(key, group);
        }

        group.Rows++;
        try
        {
            for (var i = 0; i < measureColumns.Length; i++)
            {
                var value = row[measureColumns[i]];
                if (value is null or DBNull)
                {
                    continue;
                }

                _failure = Take(group.Measures[i], spec.Measures[i].Function, value);
                if (_failure is not null)
                {
                    return false;
                }
            }
        }
        catch (OverflowException)
        {
            _failure = RowAggregatorFactory.Overflow;
            return false;
        }

        return true;
    }

    public Result<AggregateResult> Complete()
    {
        if (_failure is not null)
        {
            return _failure;
        }

        // Without grouping there is always one line, as in SQL, even over no rows.
        if (groupColumns.Length == 0 && _groups.Count == 0)
        {
            _groups.Add([], new Group([], spec.Measures.Count));
        }

        var approximate = false;
        var rows = new List<object?[]>(_groups.Count);
        try
        {
            foreach (var group in _groups.Values)
            {
                var result = new object?[groupColumns.Length + 1 + spec.Measures.Count];
                group.Key.CopyTo(result, 0);
                result[groupColumns.Length] = group.Rows;
                for (var i = 0; i < spec.Measures.Count; i++)
                {
                    var state = group.Measures[i];
                    var function = spec.Measures[i].Function;
                    approximate |= state.IsApproximate && function is AggregateFunction.Sum or AggregateFunction.Average;
                    result[groupColumns.Length + 1 + i] = function switch
                    {
                        AggregateFunction.Count => state.Count,
                        AggregateFunction.Nulls => group.Rows - state.Count,
                        AggregateFunction.Distinct => _distinctSkipped ? null : (long)(state.Distinct?.Count ?? 0),
                        AggregateFunction.Sum => state.Count == 0 ? null : state.Sum(),
                        AggregateFunction.Average => state.Count == 0 ? null : state.Average(),
                        _ => state.Extreme,
                    };
                }

                rows.Add(result);
            }
        }
        catch (OverflowException)
        {
            return RowAggregatorFactory.Overflow;
        }

        rows.Sort(CompareGroups);
        return new AggregateResult(RowAggregatorFactory.Columns(spec), rows, _rows, _truncated, approximate, _distinctSkipped);
    }

    // Runs once per row: a loop, because a lambda over the row would allocate a closure and an iterator for each one.
    private object?[] KeyOf(IReadOnlyList<object?> row)
    {
        if (groupColumns.Length == 0)
        {
            return [];
        }

        var key = new object?[groupColumns.Length];
        for (var i = 0; i < key.Length; i++)
        {
            key[i] = AggregateValues.Key(row[groupColumns[i]]);
        }

        return key;
    }

    private object?[] ShownKeyOf(IReadOnlyList<object?> row) =>
        [.. groupColumns.Select(i => row[i] is byte[] bytes ? bytes.ToArray() : row[i])];

    private Error? Take(State state, AggregateFunction function, object value)
    {
        state.Count++;
        switch (function)
        {
            case AggregateFunction.Sum or AggregateFunction.Average:
                if (!AggregateValues.TryNumber(value, out var exact, out var real, out var isApproximate))
                {
                    return RowAggregatorFactory.NotNumeric;
                }

                if (isApproximate)
                {
                    state.IsApproximate = true;
                    state.Real += real;
                    if (!double.IsFinite(state.Real) && double.IsFinite(real))
                    {
                        throw new OverflowException();
                    }
                }
                else
                {
                    state.Exact += exact;
                }

                return null;
            case AggregateFunction.Min or AggregateFunction.Max:
                if (state.Extreme is null)
                {
                    state.Extreme = value;
                    return null;
                }

                if (AggregateValues.Compare(value, state.Extreme) is not { } order)
                {
                    return RowAggregatorFactory.NotComparable;
                }

                if (function == AggregateFunction.Min ? order < 0 : order > 0)
                {
                    state.Extreme = value;
                }

                return null;
            case AggregateFunction.Distinct when !_distinctSkipped:
                if ((state.Distinct ??= []).Add(AggregateValues.Key(value)!) && ++_distinctKept > MaxDistinct)
                {
                    _distinctSkipped = true;
                    foreach (var group in _groups.Values)
                    {
                        foreach (var measure in group.Measures)
                        {
                            measure.Distinct = null;
                        }
                    }
                }

                return null;
            default:
                return null;
        }
    }

    // Nulls first, then by value; values that cannot be ordered keep a stable order by their text.
    private int CompareGroups(object?[] left, object?[] right)
    {
        for (var i = 0; i < groupColumns.Length; i++)
        {
            var (a, b) = (left[i], right[i]);
            var order = (a, b) switch
            {
                (null, null) => 0,
                (null, _) => -1,
                (_, null) => 1,
                _ => AggregateValues.Compare(a, b) ?? string.CompareOrdinal(a.ToString(), b.ToString()),
            };
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    private sealed class Group(object?[] key, int measures)
    {
        public object?[] Key { get; } = key;

        public long Rows { get; set; }

        public State[] Measures { get; } = [.. Enumerable.Range(0, measures).Select(_ => new State())];
    }

    private sealed class State
    {
        public long Count { get; set; }

        public decimal Exact { get; set; }

        public double Real { get; set; }

        public bool IsApproximate { get; set; }

        public object? Extreme { get; set; }

        public HashSet<object>? Distinct { get; set; }

        public object Sum() => IsApproximate ? Real + (double)Exact : AggregateValues.Trim(Exact);

        public object Average() => IsApproximate ? (Real + (double)Exact) / Count : AggregateValues.Average(Exact, Count);
    }

    private sealed class KeyComparer : IEqualityComparer<object?[]>
    {
        public static KeyComparer Instance { get; } = new();

        public bool Equals(object?[]? x, object?[]? y) => x!.AsSpan().SequenceEqual(y!);

        public int GetHashCode(object?[] key)
        {
            var hash = default(HashCode);
            foreach (var part in key)
            {
                hash.Add(part);
            }

            return hash.ToHashCode();
        }
    }
}
