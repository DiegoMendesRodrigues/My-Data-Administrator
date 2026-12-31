using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class SqlLiteralMaskerTests
{
    private static string Mask(string connector, string sql) =>
        new SqlLiteralMasker(new SqlDialectRegistry()).Mask(connector, sql, maskNames: false, new Dictionary<string, string>()).Value.Text;

    [Theory]
    [InlineData("mongodb", "{\"find\": \"people\", \"filter\": {\"document\": \"12345678900\"}}")]
    [InlineData("redis", "{\"read\": \"session:12345678900\"}")]
    [InlineData("sqlite", "SELECT * FROM people WHERE document = \"12345678900\"")]
    [InlineData("couchbase", "SELECT * FROM people WHERE document = \"12345678900\"")]
    [InlineData("cosmosdb", "SELECT * FROM c WHERE c.document = \"12345678900\"")]
    [InlineData("odbc", "SELECT * FROM people WHERE document = \"12345678900\"")]
    [InlineData("mysql", "SELECT * FROM people WHERE document = \"12345678900\"")]
    public void DoubleQuotedValues_NeverLeave(string connector, string sql) =>
        Assert.DoesNotContain("12345678900", Mask(connector, sql), StringComparison.Ordinal);

    [Theory]
    [InlineData("postgresql")]
    [InlineData("sqlserver")]
    [InlineData("oracle")]
    [InlineData("duckdb")]
    public void DoubleQuotedNames_StayWhenNamesAreNotMasked(string connector) =>
        Assert.Contains("\"People\"", Mask(connector, "SELECT 1 FROM \"People\""), StringComparison.Ordinal);
}
