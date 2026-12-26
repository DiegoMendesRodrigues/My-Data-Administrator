using MyDataAdministrator.Application.Abstractions.Spatial;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The binary form of shapes is not trusted (ADR-MDA-079).</summary>
public sealed class SpatialTests
{
    [Fact]
    public void Ewkb_CarriesItsSystemAndExtraDimensions()
    {
        // SRID=4326;POINT Z (1 2 3), little endian.
        var value = new SpatialValue(0, Convert.FromHexString("01010000A0E6100000000000000000F03F00000000000000400000000000000840"));

        Assert.Equal(4326, value.Srid);
        Assert.True(value.Shape!.HasExtraDimensions);
        Assert.Equal("SRID=4326;POINT(1 2)", value.ToString());
    }

    [Fact]
    public void WrittenShapes_ReadBack()
    {
        var shape = Geometry.Many(GeometryKind.Collection, [Geometry.Point(1, 2), Geometry.Polygon([[0, 0, 4, 0, 4, 4, 0, 0]])]);

        var read = Wkb.TryRead(Wkb.Write(shape))!;

        Assert.Equal(Wkt.Write(shape, int.MaxValue), Wkt.Write(read.Geometry, int.MaxValue));
    }

    [Theory]
    [InlineData("")]
    [InlineData("01")]
    [InlineData("0102000000FFFFFF7F")]
    [InlineData("0103000000FFFFFFFF")]
    [InlineData("0107000000FFFFFF7F")]
    [InlineData("0108000000000000")]
    public void MalformedBytes_AreUnreadableAndNeverThrow(string hex)
    {
        var value = new SpatialValue(0, Convert.FromHexString(hex));

        Assert.Null(value.Shape);
        Assert.NotNull(value.ToString());
    }

    [Fact]
    public void DeeplyNestedCollections_AreRefused()
    {
        var nested = string.Concat(Enumerable.Repeat("010700000001000000", 1000)) + "010700000000000000";

        Assert.Null(Wkb.TryRead(Convert.FromHexString(nested)));
    }

    [Theory]
    [InlineData("""{"type":"Point","coordinates":[-46.6,-23.5]}""", "POINT(-46.6 -23.5)")]
    [InlineData("""{"type":"LineString","coordinates":[[0,0],[1,1]]}""", "LINESTRING(0 0,1 1)")]
    public void GeoJsonGeometry_IsRead(string json, string wkt) => Assert.Equal(wkt, Wkt.Write(GeoJson.TryRead(json)!, int.MaxValue));

    [Theory]
    [InlineData("""{"type":"Point","coordinates":"x"}""")]
    [InlineData("""{"type":"Feature","geometry":null}""")]
    [InlineData("""{"type":"book"}""")]
    [InlineData("not json")]
    public void OtherDocuments_AreNotShapes(string json) => Assert.Null(GeoJson.TryRead(json));

    [Theory]
    [InlineData("public.geometry(Point,4326)", true)]
    [InlineData("point", true)]
    [InlineData("endpoint_type", false)]
    [InlineData(null, false)]
    public void SpatialTypeNames_AreTheWholeName(string? type, bool spatial) => Assert.Equal(spatial, SpatialTypes.IsSpatial(type));
}
