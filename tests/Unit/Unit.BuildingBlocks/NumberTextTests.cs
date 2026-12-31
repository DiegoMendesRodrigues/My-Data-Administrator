using System.Globalization;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.UnitTests.BuildingBlocks;

/// <summary>Which numbers a decimal holds as they were written: what it would round must not be stored as if it were the same.</summary>
public sealed class NumberTextTests
{
    [Theory]
    [InlineData("0", true)]
    [InlineData("-0.00", true)]
    [InlineData("1.50", true)]
    [InlineData("79228162514264337593543950335", true)]
    [InlineData("0.0000000000000000000000000001", true)]
    [InlineData("0.00000000000000000000000000001", false)]
    [InlineData("1.23456789012345678901234567891", false)]
    [InlineData("12345678901234567890.1234567891", false)]
    [InlineData("1.000000000000000000000000000000000", true)]
    [InlineData("1e-28", true)]
    [InlineData("1e-29", false)]
    [InlineData("1.5E3", true)]
    public void IsExact_OnlyWhenNothingIsRounded(string text, bool exact) =>
        Assert.Equal(exact, NumberText.IsExact(text, decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("1.50", "1.5")]
    [InlineData("+007", "7")]
    [InlineData("1500", "1.5e3")]
    [InlineData("-0.0", "0")]
    [InlineData("0e99", "0")]
    [InlineData(".5", "0.5")]
    [InlineData("5.", "5")]
    [InlineData(" 1 ", "1")]
    [InlineData("0.001", "1E-3")]
    public void Normalize_GivesOneTextToOneNumber(string a, string b) => Assert.Equal(NumberText.Normalize(a), NumberText.Normalize(b));

    [Theory]
    [InlineData("1", "-1")]
    [InlineData("10", "1")]
    [InlineData("0.1", "0.01")]
    [InlineData("99999999999999999999999999999999999991", "99999999999999999999999999999999999992")]
    public void Normalize_KeepsDifferentNumbersApart(string a, string b) => Assert.NotEqual(NumberText.Normalize(a), NumberText.Normalize(b));

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("NaN")]
    [InlineData("1,5")]
    [InlineData("1e")]
    [InlineData("1e99999999999")]
    [InlineData("--1")]
    public void Normalize_LeavesWhatIsNotANumberAsItIs(string text) => Assert.Equal(text, NumberText.Normalize(text));
}
