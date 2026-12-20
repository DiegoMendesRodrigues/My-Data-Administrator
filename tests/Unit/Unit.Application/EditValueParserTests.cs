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
    [InlineData("true", true)]
    [InlineData("0", false)]
    public void Boolean_AcceptsTheShortForms(string text, bool expected) =>
        Assert.Equal(expected, EditValueParser.Parse(BrowseValueKind.Boolean, text).Value);

    [Theory]
    [InlineData(BrowseValueKind.Binary)]
    [InlineData(BrowseValueKind.Other)]
    public void BinaryAndOtherKinds_AreNotEditable(BrowseValueKind kind)
    {
        Assert.False(EditValueParser.IsEditable(kind));
        Assert.Equal("edit.column_not_editable", EditValueParser.Parse(kind, "x").Error!.Code);
    }
}
