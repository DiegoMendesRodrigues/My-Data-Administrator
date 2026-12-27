using MyDataAdministrator.Application.Search;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The text of a finding as the row writes it, which the filter of the grid receives (ADR-MDA-083).</summary>
public sealed class SearchMatchTests
{
    [Theory]
    [InlineData("Alícia Barros", "barros", "Barros")]
    [InlineData("Alícia Barros", "alicia", "Alícia")]
    [InlineData("42", "4", "4")]
    [InlineData("Bruna", "xyz", "xyz")]
    public void AsWritten_KeepsTheCaseAndAccentsOfTheValue(string value, string term, string expected) =>
        Assert.Equal(expected, SearchDataUseCase.AsWritten(value, term));
}
