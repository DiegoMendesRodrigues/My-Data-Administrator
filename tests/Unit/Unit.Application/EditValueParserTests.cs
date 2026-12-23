using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.DataEditing;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Cell text to typed value: invariant culture, no loss (ADR-MDA-018).</summary>
public sealed class EditValueParserTests
{
    [Fact]
    public void Decimal_KeepsEveryDigit_WhateverTheThreadCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            Assert.Equal(1234567890.1234567m, EditValueParser.Parse(BrowseValueKind.Decimal, "1234567890.1234567").Value);
            Assert.True(EditValueParser.Parse(BrowseValueKind.Decimal, "1.234,56").IsFailure);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void DateTime_WithAnOffsetKeepsTheOffset_AndWithoutOneStaysLocal()
    {
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.FromHours(-3)), EditValueParser.Parse(BrowseValueKind.DateTime, "2026-12-20T08:30:00-03:00").Value);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.Zero), EditValueParser.Parse(BrowseValueKind.DateTime, "2026-12-20T08:30:00Z").Value);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 30, 0, 123, DateTimeKind.Unspecified).AddTicks(4567), EditValueParser.Parse(BrowseValueKind.DateTime, "2026-12-20T08:30:00.1234567").Value);
        Assert.Equal(new DateTime(2026, 12, 20), EditValueParser.Parse(BrowseValueKind.DateTime, "2026-12-20").Value);
        Assert.True(EditValueParser.Parse(BrowseValueKind.DateTime, "ontem").IsFailure);
    }

    [Fact]
    public void NullIsExplicit_AndEmptyTextIsText()
    {
        Assert.Null(EditValueParser.Parse(BrowseValueKind.Integer, null).Value);
        Assert.Equal(string.Empty, EditValueParser.Parse(BrowseValueKind.Text, string.Empty).Value);
        Assert.True(EditValueParser.Parse(BrowseValueKind.Integer, string.Empty).IsFailure);
    }

    [Theory]
    [InlineData("01/02/2026")]
    [InlineData("1.2.2026 10:00")]
    [InlineData("22-12-2026")]
    public void ADateInDayMonthNotation_IsRefused_NotGuessed(string text) =>
        Assert.True(EditValueParser.Parse(BrowseValueKind.DateTime, text).IsFailure);

    [Theory]
    [InlineData("true", true)]
    [InlineData("0", false)]
    public void Boolean_AcceptsTheShortForms(string text, bool expected) =>
        Assert.Equal(expected, EditValueParser.Parse(BrowseValueKind.Boolean, text).Value);

    [Theory]
    [InlineData("True", 1L)]
    [InlineData("true", 1L)]
    [InlineData("FALSE", 0L)]
    public void Integer_AcceptsYesAndNo(string text, long expected) =>
        Assert.Equal(expected, EditValueParser.Parse(BrowseValueKind.Integer, text).Value);

    [Fact]
    public void OtherKind_IsNotEditable()
    {
        Assert.False(EditValueParser.IsEditable(BrowseValueKind.Other));
        Assert.Equal("edit.column_not_editable", EditValueParser.Parse(BrowseValueKind.Other, "x").Error!.Code);
    }

    [Theory]
    [InlineData("0xDEADBEEF", new byte[] { 0xDE, 0xAD, 0xBE, 0xEF })]
    [InlineData("de ad be ef", new byte[] { 0xDE, 0xAD, 0xBE, 0xEF })]
    [InlineData("", new byte[0])]
    public void Binary_IsParsedFromHexadecimalText(string text, byte[] expected)
    {
        Assert.True(EditValueParser.IsEditable(BrowseValueKind.Binary));
        Assert.Equal(expected, (byte[])EditValueParser.Parse(BrowseValueKind.Binary, text).Value!);
    }

    [Theory]
    [InlineData("0xABC")]
    [InlineData("zz")]
    public void Binary_RefusesBadHexadecimal(string text) =>
        Assert.Equal("edit.binary_invalid", EditValueParser.Parse(BrowseValueKind.Binary, text).Error!.Code);

    [Fact]
    public void Binary_RefusesMoreThanTheLimit() =>
        Assert.Equal("edit.binary_invalid", EditValueParser.Parse(BrowseValueKind.Binary, new string('A', (EditValueParser.MaxBinaryBytes + 1) * 2)).Error!.Code);

    // The result must not depend on the time zone of the computer, whatever the notation of the offset.
    [Theory]
    [InlineData("2026-12-20 08:30:00+02:00", 2)]
    [InlineData("2026-12-20 08:30:00+02", 2)]
    [InlineData("2026-12-20T08:30:00.0000000+02:00", 2)]
    [InlineData("2026-12-20 08:30:00Z", 0)]
    [InlineData("2026-12-20 08:30:00-11:00", -11)]
    public void DateTime_WithAnOffsetInAnyNotation_KeepsTheTimeAndTheOffset(string text, int hours)
    {
        var value = Assert.IsType<DateTimeOffset>(EditValueParser.Parse(BrowseValueKind.DateTime, text).Value);

        Assert.Equal(new DateTime(2026, 12, 20, 8, 30, 0), value.DateTime);
        Assert.Equal(TimeSpan.FromHours(hours), value.Offset);
    }

    [Theory]
    [InlineData("9223372036854775807", 9223372036854775807L)]
    [InlineData("-9223372036854775808", -9223372036854775808L)]
    [InlineData(" 7 ", 7L)]
    public void Integer_AcceptsTheWholeRange(string text, long expected) =>
        Assert.Equal(expected, EditValueParser.Parse(BrowseValueKind.Integer, text).Value);

    [Theory]
    [InlineData(BrowseValueKind.Integer, "9223372036854775808")]
    [InlineData(BrowseValueKind.Integer, "1.0")]
    [InlineData(BrowseValueKind.Integer, "1,000")]
    [InlineData(BrowseValueKind.Decimal, "1,000.5")]
    [InlineData(BrowseValueKind.Decimal, "79228162514264337593543950336")]
    [InlineData(BrowseValueKind.Decimal, "NaN")]
    [InlineData(BrowseValueKind.Boolean, "2")]
    [InlineData(BrowseValueKind.Boolean, "")]
    [InlineData(BrowseValueKind.DateTime, "2026-02-30")]
    [InlineData(BrowseValueKind.DateTime, "")]
    [InlineData(BrowseValueKind.DateTime, "31/12/2026")]
    public void AValueOutOfTheRangeOrOfTheFormat_IsRefused(BrowseValueKind kind, string text) =>
        Assert.Equal("edit.value_invalid", EditValueParser.Parse(kind, text).Error!.Code);
}
