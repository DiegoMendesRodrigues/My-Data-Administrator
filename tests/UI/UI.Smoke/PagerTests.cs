using MyDataAdministrator.Presentation.Controls.Services;

namespace MyDataAdministrator.UI.Smoke;

public sealed class PagerTests
{
    [Theory]
    [InlineData(1, 1, "1")]
    [InlineData(1, 40, "1 2 3 4 … 40")]
    [InlineData(20, 40, "1 … 19 20 21 … 40")]
    [InlineData(40, 40, "1 … 37 38 39 40")]
    [InlineData(2, 7, "1 2 3 4 5 6 7")]
    public void Shows_first_last_and_the_neighbours(int page, int count, string expected) =>
        Assert.Equal(expected, string.Join(' ', Pager.Numbers(page, count).Select(n => n?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "…")));
}
