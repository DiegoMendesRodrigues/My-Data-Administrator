using System.Numerics;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.Engines.Data;

namespace MyDataAdministrator.UnitTests.Data;

public sealed class RowAggregatorTests
{
    private static readonly AggregateFunction[] All = Enum.GetValues<AggregateFunction>();

    private static AggregateSpec Spec(string[] groups, params AggregateFunction[] functions) =>
        new(groups, [.. functions.Select(f => new AggregateMeasure("v", f))]);

    private static AggregateResult Run(AggregateSpec spec, params object?[][] rows)
    {
        var aggregator = new RowAggregatorFactory().Create(["g", "v"], spec).Value;
        foreach (var row in rows)
        {
            aggregator.Add(row);
        }

        var result = aggregator.Complete();
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public void Groups_WithNulls_IgnoreThemInTheCalculations()
    {
        var result = Run(Spec(["g"], All), ["b", 1], ["a", 1], ["a", 2L], ["a", null], [null, 5], ["a", 2]);

        Assert.Equal([null, "a", "b"], result.Rows.Select(r => r[0]));
        // rows, count, distinct, nulls, sum, average, min, max
        Assert.Equal(new object?[] { "a", 4L, 3L, 2L, 1L, 5m, 1.666667m, 1, 2L }, result.Rows[1]);
        Assert.Equal(6, result.SourceRows);
        Assert.False(result.Approximate);
    }

    [Fact]
    public void NoGroup_OverNoRows_GivesOneLine()
    {
        var result = Run(Spec([], All));

        Assert.Equal(new object?[] { 0L, 0L, 0L, 0L, null, null, null, null }, Assert.Single(result.Rows));
    }

    [Fact]
    public void WholeNumbers_AverageWithDecimals_AndSumPastTheirType()
    {
        var average = Run(Spec([], AggregateFunction.Sum, AggregateFunction.Average), ["a", int.MaxValue], ["a", int.MaxValue], ["a", 1]);
        Assert.Equal(4294967295m, average.Rows[0][1]);
        Assert.Equal(1431655765m, average.Rows[0][2]);
        Assert.Equal(1.5m, Run(Spec([], AggregateFunction.Average), ["a", 1], ["a", 2]).Rows[0][1]);
    }

    [Theory]
    [InlineData("aggregate.overflow")]
    [InlineData("aggregate.not_numeric")]
    [InlineData("aggregate.not_comparable")]
    public void Failure_HasNoPartialValue(string code)
    {
        object?[][] rows = code switch
        {
            "aggregate.overflow" => [["a", decimal.MaxValue], ["a", decimal.MaxValue]],
            "aggregate.not_numeric" => [["a", 1], ["a", "x"]],
            _ => [["a", 1], ["a", "x"]],
        };
        var function = code == "aggregate.not_comparable" ? AggregateFunction.Max : AggregateFunction.Sum;
        var aggregator = new RowAggregatorFactory().Create(["g", "v"], Spec([], function)).Value;
        foreach (var row in rows)
        {
            aggregator.Add(row);
        }

        var result = aggregator.Complete();

        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public void FloatingPoint_IsMarkedApproximate_AndHugeIntegersStayExact()
    {
        Assert.True(Run(Spec([], AggregateFunction.Sum), ["a", 0.1d], ["a", 0.2f]).Approximate);
        var huge = Run(Spec([], AggregateFunction.Sum), ["a", new BigInteger(long.MaxValue)], ["a", new BigInteger(long.MaxValue)]);
        Assert.Equal(2m * long.MaxValue, huge.Rows[0][1]);
    }

    [Fact]
    public void Text_IsComparedExactly()
    {
        var result = Run(Spec(["g"], AggregateFunction.Count), ["a", 1], ["A", 1], ["a ", 1], ["á", 1]);

        Assert.Equal(4, result.Rows.Count);
    }

    [Fact]
    public void Limits_CutGroups_AndGiveUpDistinct()
    {
        var aggregator = new RowAggregator(Spec(["g"], AggregateFunction.Distinct), [0], [1]) { MaxGroups = 2, MaxDistinct = 3 };
        for (var i = 0; i < 10; i++)
        {
            aggregator.Add([i % 5, i]);
        }

        var result = aggregator.Complete().Value;

        Assert.True(result.Truncated);
        Assert.True(result.DistinctSkipped);
        Assert.Equal(2, result.Rows.Count);
        Assert.All(result.Rows, r => Assert.Null(r[2]));
        Assert.Equal(10, result.SourceRows);
    }

    [Fact]
    public void Server_Rows_GiveTheSameValuesAsTheLoadedOnes()
    {
        var spec = Spec(["g"], All);
        var local = Run(spec, ["a", 1], ["a", 2], ["a", null], ["a", 2]);

        // Group, rows, then count, distinct, nulls (count), sum, average (sum and count), min, max.
        var server = new RowAggregatorFactory().FromServer(spec, [["a", 4L, 3, 2L, 3, 5m, 5L, 3, 1, 2]]).Value;

        Assert.Equal(local.Rows[0].Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)),
            server.Rows[0].Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("x", "g")]
    [InlineData("v", "x")]
    public void UnknownOrRepeatedColumns_AreRefused(string measure, string group)
    {
        var factory = new RowAggregatorFactory();
        Assert.True(factory.Create(["g", "v"], new([group], [new(measure, AggregateFunction.Count)])).IsFailure);
        Assert.Equal("aggregate.column_ambiguous", factory.Create(["v", "v"], new([], [new("v", AggregateFunction.Count)])).Error!.Code);
    }
}
