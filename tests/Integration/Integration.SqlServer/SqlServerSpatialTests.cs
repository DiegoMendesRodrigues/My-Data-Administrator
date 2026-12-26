using MyDataAdministrator.Connectors.SqlServer;

namespace MyDataAdministrator.IntegrationTests.SqlServer;

/// <summary>The serialization of [MS-SSCLRT], with bytes taken from SQL Server (ADR-MDA-079); no server needed.</summary>
public sealed class SqlServerSpatialTests
{
    [Theory]
    [InlineData("00000000010C00000000000024400000000000003440", false, "POINT(10 20)")]
    [InlineData("E6100000010CCDCCCCCCCC8C37C0713D0AD7A35047C0", true, "SRID=4326;POINT(-46.63 -23.55)")]
    [InlineData("110F0000011400000000000000000000000000000000000000000000F03F0000000000000040", false, "SRID=3857;LINESTRING(0 0,1 2)")]
    [InlineData("00000000010F000000000000F03F000000000000004000000000000008400000000000001040", false, "POINT(1 2)")]
    public void Shapes_AreRead(string hex, bool geography, string text) =>
        Assert.Equal(text, SqlServerSpatial.Read(Convert.FromHexString(hex), geography)!.ToString());

    [Theory]
    [InlineData("0000000002040300000000000000000000000000000000000000000000000000F03F000000000000F03F0000000000000040000000000000000001000000020000000001000000FFFFFFFF0000000008")]
    [InlineData("000000000104FFFFFF7F")]
    [InlineData("0000000009")]
    [InlineData("")]
    public void CurvesAndMalformedBytes_AreNotRead(string hex) => Assert.Null(SqlServerSpatial.Read(Convert.FromHexString(hex), false));
}
