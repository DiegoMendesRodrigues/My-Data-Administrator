using MyDataAdministrator.Connectors.MySql;
using MySqlConnector;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Dates of MySQL and MariaDB reach the application as <see cref="DateTime"/>, so that they can be saved and exported.</summary>
public sealed class MySqlDateTests
{
    [Fact]
    public void ADateOfTheDriverBecomesADateTime() =>
        Assert.Equal(new DateTime(2026, 12, 17, 13, 25, 53), MySqlFamilyProvider.Normalize(new MySqlDateTime(2026, 12, 17, 13, 25, 53, 0)));

    [Fact]
    public void AZeroDateStaysAsText() => Assert.Equal("0000-00-00", MySqlFamilyProvider.Normalize(new MySqlDateTime()));

    [Fact]
    public void OtherValuesAreNotTouched() => Assert.Equal(5L, MySqlFamilyProvider.Normalize(5L));
}
