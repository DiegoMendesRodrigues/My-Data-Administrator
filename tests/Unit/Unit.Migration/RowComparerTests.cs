using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.UnitTests.Migration;

/// <summary>The normalizer and the hash comparison of rows (ADR-MDA-076).</summary>
public sealed class RowComparerTests
{
    private static readonly RowComparer Comparer = new();

    private static RowColumnRule Rule(
        BrowseValueKind kind, BrowseValueKind? target = null, string? type = null, string? targetType = null, bool key = false) =>
        new(kind, target ?? kind, type, targetType ?? type, key);

    private static bool Equal(
        RowColumnRule rule, object? source, object? target, DataCompareOptions? options = null,
        string from = "sqlite", string to = "postgresql") =>
        Comparer.Create([rule], from, to, options ?? new DataCompareOptions(), 0).AreEqual(0, source, target);

    public static TheoryData<BrowseValueKind, object?, object?> Equivalent => new()
    {
        { BrowseValueKind.Decimal, 10.500m, 10.5d },
        { BrowseValueKind.Decimal, "1.00", 1L },
        { BrowseValueKind.Decimal, 0.1f, 0.1d },
        { BrowseValueKind.Decimal, -0.0d, 0m },
        { BrowseValueKind.Integer, 7, 7L },
        { BrowseValueKind.Boolean, true, 1L },
        { BrowseValueKind.Boolean, "f", false },
        { BrowseValueKind.DateTime, "2026-01-31", new DateOnly(2026, 1, 31) },
        { BrowseValueKind.DateTime, "2026-01-31 10:20:30", new DateTime(2026, 1, 31, 10, 20, 30, DateTimeKind.Utc) },
        { BrowseValueKind.DateTime, new DateTimeOffset(2026, 1, 31, 7, 0, 0, TimeSpan.FromHours(-3)), new DateTime(2026, 1, 31, 10, 0, 0) },
        { BrowseValueKind.DateTime, "10:20:30", new TimeSpan(10, 20, 30) },
        { BrowseValueKind.DateTime, "0000-00-00", null },
        { BrowseValueKind.Binary, new byte[] { 0, 255 }, new byte[] { 0, 255 } },
    };

    [Theory]
    [MemberData(nameof(Equivalent))]
    public void ValuesOfEquivalentTypes_AreEqual(BrowseValueKind kind, object? source, object? target) =>
        Assert.True(Equal(Rule(kind), source, target));

    [Fact]
    public void Differences_AreNotHidden()
    {
        Assert.False(Equal(Rule(BrowseValueKind.Text), "a", "A"));
        Assert.False(Equal(Rule(BrowseValueKind.Text), "a ", "a"));
        Assert.False(Equal(Rule(BrowseValueKind.Text), "", null));
        Assert.False(Equal(Rule(BrowseValueKind.Decimal), 1.0001m, 1.0002m));
        Assert.False(Equal(Rule(BrowseValueKind.Boolean), 2L, true));
        Assert.False(Equal(Rule(BrowseValueKind.DateTime), new DateTime(2026, 1, 1, 0, 0, 1), new DateTime(2026, 1, 1)));
    }

    [Fact]
    public void Options_AndTheTypes_SayWhatIsEqual()
    {
        Assert.True(Equal(Rule(BrowseValueKind.Text), "a ", "a", new DataCompareOptions(TrimTrailingSpaces: true)));
        Assert.True(Equal(Rule(BrowseValueKind.Text, type: "CHAR(5)"), "a    ", "a"));
        Assert.True(Equal(Rule(BrowseValueKind.Text), "", null, new DataCompareOptions(EmptyIsNull: true)));
        Assert.True(Equal(Rule(BrowseValueKind.Text), "", null, to: "oracle"));
        Assert.True(Equal(Rule(BrowseValueKind.Decimal), 1.004m, 1.001m, new DataCompareOptions(NumericDecimals: 2)));

        // The cut of the tolerance: close values on opposite sides still differ.
        Assert.False(Equal(Rule(BrowseValueKind.Decimal), 1.0049m, 1.0051m, new DataCompareOptions(NumericDecimals: 2)));
        var late = new DateTime(2026, 1, 1, 10, 0, 0).AddMilliseconds(400);
        Assert.False(Equal(Rule(BrowseValueKind.DateTime), late, new DateTime(2026, 1, 1, 10, 0, 0)));
        Assert.True(Equal(Rule(BrowseValueKind.DateTime), late, new DateTime(2026, 1, 1, 10, 0, 0), new DataCompareOptions(DatePrecision: DatePrecision.Seconds)));

        // The precision both columns hold: MySQL's datetime keeps no fraction.
        Assert.True(Equal(Rule(BrowseValueKind.DateTime, type: "datetime"), late, new DateTime(2026, 1, 1, 10, 0, 0), from: "mysql"));
    }

    [Fact]
    public void GuidsAndJson_AreComparedByWhatTheyMean()
    {
        var id = Guid.NewGuid();
        Assert.True(Equal(Rule(BrowseValueKind.Text, BrowseValueKind.Other, "TEXT", "uuid"), id.ToString("B").ToUpperInvariant(), id));
        Assert.True(Equal(Rule(BrowseValueKind.Other, type: "jsonb"), """{"b":1,"a":[2,3]}""", """{ "a": [2, 3], "b": 1 }"""));
        Assert.False(Equal(Rule(BrowseValueKind.Other, type: "jsonb"), """{"a":[3,2]}""", """{"a":[2,3]}"""));
    }

    [Fact]
    public void WhatHasNoEquivalence_IsNotComparable()
    {
        Assert.False(Comparer.IsComparable(Rule(BrowseValueKind.Other, type: "geography"), "sqlserver", "sqlserver"));
        Assert.False(Comparer.IsComparable(Rule(BrowseValueKind.DateTime, type: "timestamp"), "sqlserver", "sqlite"));
        Assert.False(Comparer.IsComparable(Rule(BrowseValueKind.Binary, BrowseValueKind.Integer), "sqlite", "sqlite"));
        Assert.True(Comparer.IsComparable(Rule(BrowseValueKind.Other, BrowseValueKind.Integer, "NUMBER(10)", "INTEGER"), "oracle", "sqlite"));

        // A value the driver could not read is refused, not compared with itself.
        var comparison = Comparer.Create([Rule(BrowseValueKind.Other)], "postgresql", "postgresql", new DataCompareOptions(), 0);
        Assert.False(comparison.TryHash(["<tsvector>"], true, out _, out var bad));
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Rows_AreClassifiedByKeyWhateverTheOrder()
    {
        RowColumnRule[] rules = [Rule(BrowseValueKind.Text, key: true), Rule(BrowseValueKind.Integer)];
        var comparison = Comparer.Create(rules, "sqlite", "sqlite", new DataCompareOptions(TrimTrailingSpaces: true), 0);
        RowHashes Hash(string key, long? value)
        {
            Assert.True(comparison.TryHash([key, value], true, out var hashes, out _));
            return hashes;
        }

        Assert.True(comparison.AddSource(Hash("a", 1)));
        Assert.True(comparison.AddSource(Hash("b", 2)));
        Assert.True(comparison.AddSource(Hash("c", null)));

        // Options never merge keys, and the same key twice is refused.
        Assert.True(comparison.AddSource(Hash("a ", 1)));
        Assert.False(comparison.AddSource(Hash("a", 9)));

        Assert.Equal(RowMatch.Different, comparison.AddTarget(Hash("b", 3), out _));
        Assert.Equal(RowMatch.Same, comparison.AddTarget(Hash("a", 1), out _));
        Assert.Equal(RowMatch.OnlyTarget, comparison.AddTarget(Hash("A", 1), out _));
        Assert.Equal(RowMatch.DuplicateKey, comparison.AddTarget(Hash("A", 1), out _));
        Assert.Equal(RowMatch.DuplicateKey, comparison.AddTarget(Hash("a", 1), out _));
        Assert.Equal(2, comparison.OnlyInSource);
        Assert.True(comparison.IsOnlyInSource(Hash("c", null).Key));
        Assert.False(comparison.IsOnlyInSource(Hash("a", 1).Key));
    }

    [Fact]
    public void NumbersThatADecimalCannotHold_AreNotRoundedIntoEquality()
    {
        Assert.False(Equal(Rule(BrowseValueKind.Decimal), "12345678901234567890123456789.1", "12345678901234567890123456789.2"));
        Assert.False(Equal(Rule(BrowseValueKind.Decimal), 1e-30, 2e-30));
        Assert.False(Equal(Rule(BrowseValueKind.Decimal), 1e-30, 0m));
        Assert.True(Equal(Rule(BrowseValueKind.Decimal), "12345678901234567890123456789.10", "12345678901234567890123456789.1"));
        Assert.True(Equal(Rule(BrowseValueKind.Decimal), 1e300, "1E+300"));
        Assert.True(Equal(Rule(BrowseValueKind.Decimal), 1e-30, "0.0000000000000000000000000000010"));
    }

    [Fact]
    public void KeysThatDifferPastTheDigitsOfADecimal_AreTwoRows()
    {
        var comparison = Comparer.Create([Rule(BrowseValueKind.Decimal, key: true)], "oracle", "oracle", new DataCompareOptions(), 0);
        Assert.True(comparison.TryHash(["12345678901234567890123456789012345671"], true, out var one, out _));
        Assert.True(comparison.TryHash(["12345678901234567890123456789012345672"], true, out var two, out _));

        Assert.NotEqual(one.Key, two.Key);
    }
}
