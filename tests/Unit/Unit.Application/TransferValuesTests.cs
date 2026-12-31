using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.DataTransfer;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Conversion of a source value to the type of the target column keeps precision, date and offset (RF-MDA-044, ADR-MDA-027).</summary>
public sealed class TransferValuesTests
{
    [Fact]
    public void Decimal_KeepsEveryDigit()
    {
        var value = 1234567890.123456789012345678m;

        Assert.Equal(value, TransferValues.Convert(value, BrowseValueKind.Decimal).Value);
        Assert.Equal(value, TransferValues.Convert("1234567890.123456789012345678", BrowseValueKind.Decimal).Value);
    }

    [Fact]
    public void DateTimeOffset_KeepsTheOffset_AndDateTimeKeepsItsTicks()
    {
        var offset = new DateTimeOffset(2026, 12, 21, 10, 30, 45, 123, TimeSpan.FromHours(-3)).AddTicks(4567);
        var local = new DateTime(2026, 12, 21, 10, 30, 45, DateTimeKind.Unspecified).AddTicks(1234567);

        var o = (DateTimeOffset)TransferValues.Convert(offset, BrowseValueKind.DateTime).Value!;
        var d = (DateTime)TransferValues.Convert(local, BrowseValueKind.DateTime).Value!;

        Assert.Equal((offset, TimeSpan.FromHours(-3)), (o, o.Offset));
        Assert.Equal(local, d);
        Assert.Equal(new DateTime(2026, 12, 21), TransferValues.Convert(new DateOnly(2026, 12, 21), BrowseValueKind.DateTime).Value);
    }

    [Fact]
    public void TheTextOfADateWithOffset_ComesBackAsADateTimeOffset()
    {
        var back = TransferValues.Convert("2026-12-21T10:30:45.1234567-03:00", BrowseValueKind.DateTime).Value;

        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 30, 45, TimeSpan.FromHours(-3)).AddTicks(1234567), Assert.IsType<DateTimeOffset>(back));
    }

    [Theory]
    [InlineData(5, BrowseValueKind.Integer, 5L)]
    [InlineData((short)7, BrowseValueKind.Decimal, 7)]
    [InlineData(1, BrowseValueKind.Boolean, true)]
    [InlineData(0, BrowseValueKind.Boolean, false)]
    [InlineData("TRUE", BrowseValueKind.Boolean, true)]
    [InlineData("42", BrowseValueKind.Integer, 42L)]
    public void NumbersAndBooleans_AreConvertedToTheTargetKind(object value, BrowseValueKind kind, object expected)
    {
        var converted = TransferValues.Convert(value, kind).Value;

        Assert.Equal(kind == BrowseValueKind.Decimal ? (object)Convert.ToDecimal(expected, System.Globalization.CultureInfo.InvariantCulture) : expected, converted);
    }

    [Fact]
    public void TextTakesTheInvariantFormOfAnyValue()
    {
        Assert.Equal("1.5", TransferValues.Convert(1.5d, BrowseValueKind.Text).Value);
        Assert.Equal("10.50", TransferValues.Convert(10.50m, BrowseValueKind.Text).Value);
        Assert.Equal("3d6c5b5a-0000-0000-0000-000000000001", TransferValues.Convert(Guid.Parse("3d6c5b5a-0000-0000-0000-000000000001"), BrowseValueKind.Text).Value);
        Assert.Equal("0A0B", TransferValues.Convert(new byte[] { 10, 11 }, BrowseValueKind.Text).Value);
    }

    [Fact]
    public void NullStaysNull_BytesStayBytes_AndAMismatchIsAnErrorWithoutTheValue()
    {
        Assert.Null(TransferValues.Convert(DBNull.Value, BrowseValueKind.Integer).Value);
        Assert.Same(Array.Empty<byte>(), TransferValues.Convert(Array.Empty<byte>(), BrowseValueKind.Binary).Value);
        Assert.Equal(TransferValues.InvalidCode, TransferValues.Convert("abc", BrowseValueKind.Integer).ErrorCode);
        Assert.Equal(TransferValues.InvalidCode, TransferValues.Convert("abc", BrowseValueKind.Binary).ErrorCode);
        Assert.Equal(TransferValues.InvalidCode, TransferValues.Convert(2, BrowseValueKind.Boolean).ErrorCode);
    }

    // Through a decimal, a small number became zero and a large one was refused.
    [Theory]
    [InlineData(1e-30)]
    [InlineData(1.23456789012345e-20)]
    [InlineData(1e300)]
    [InlineData(double.NaN)]
    public void ADouble_GoesToAnApproximateColumnAsItIs(double value) =>
        Assert.Equal(value, TransferValues.Convert(value, BrowseValueKind.Decimal, "DOUBLE").Value);

    [Fact]
    public void ANumberTheTargetCannotHold_IsAnError_NotZero()
    {
        Assert.Equal(TransferValues.InvalidCode, TransferValues.Convert(1e-30, BrowseValueKind.Decimal, "NUMERIC(38,10)").ErrorCode);
        Assert.Equal(TransferValues.InvalidCode, TransferValues.Convert("12345678901234567890123456789.55", BrowseValueKind.Decimal, "NUMERIC(38,2)").ErrorCode);
    }
}
