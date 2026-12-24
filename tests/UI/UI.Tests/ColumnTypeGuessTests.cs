using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

public sealed class ColumnTypeGuessTests
{
    [Theory]
    [InlineData("1|2|", AdminColumnType.Integer)]
    [InlineData("1|3000000000", AdminColumnType.BigInteger)]
    [InlineData("007|010", AdminColumnType.Text)]
    [InlineData("2.50|13", AdminColumnType.Decimal)]
    [InlineData("true|False", AdminColumnType.Boolean)]
    [InlineData("2026-01-10", AdminColumnType.Date)]
    [InlineData("10/01/2026", AdminColumnType.Text)]
    [InlineData("2026-01-10 08:30:00", AdminColumnType.DateTime)]
    [InlineData("2026-01-10T08:30:00Z", AdminColumnType.DateTimeOffset)]
    [InlineData("1|abc", AdminColumnType.Text)]
    [InlineData("", AdminColumnType.Text)]
    public void SuggestsOnlyWhatTheImportCanConvertBack(string values, AdminColumnType expected) =>
        Assert.Equal(expected, ColumnTypeGuess.Of(values.Split('|')).Type);
}
