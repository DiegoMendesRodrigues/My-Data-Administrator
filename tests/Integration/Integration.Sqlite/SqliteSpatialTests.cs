using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Connectors.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Sqlite;

/// <summary>GeoPackage geometries (ADR-MDA-079): header, envelope and well-known binary.</summary>
public sealed class SqliteSpatialTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "mda-gpkg-" + Guid.NewGuid().ToString("N") + ".gpkg");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private static byte[] GeoPackage(byte flags, byte[] envelope, int srid, byte[] wkb)
    {
        var header = new byte[] { (byte)'G', (byte)'P', 0, flags, 0, 0, 0, 0 };
        BitConverter.TryWriteBytes(header.AsSpan(4), srid);
        return [.. header, .. envelope, .. wkb];
    }

    [Fact]
    public async Task Geometries_AreRead_AndOtherBlobsStayBytes()
    {
        var point = Wkb.Write(Geometry.Point(-46.63, -23.55));
        var plain = GeoPackage(1, [], 4326, point);
        var withEnvelope = GeoPackage(3, new byte[32], 4326, point);
        var broken = GeoPackage(1, [], 4326, [1, 2, 3]);
        await using (var connection = new SqliteConnection($"Data Source={_path}"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE places(id INTEGER PRIMARY KEY, geom POINT, raw BLOB); INSERT INTO places VALUES (1, $a, $a), (2, $b, NULL), (3, $c, NULL)";
            command.Parameters.AddWithValue("$a", plain);
            command.Parameters.AddWithValue("$b", withEnvelope);
            command.Parameters.AddWithValue("$c", broken);
            await command.ExecuteNonQueryAsync(Ct);
        }

        var connector = new SqliteConnector(TimeProvider.System);
        var options = new ConnectionOptions(_path, null, null, null, true, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        await using var session = (await connector.ConnectionFactory.OpenAsync(options, Ct)).Value;
        var result = (await connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("SELECT geom, raw FROM places ORDER BY id", new Dictionary<string, object?>(), null, false), null, Ct)).Value;
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in result.ResultSets.Single().Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        Assert.Equal("SRID=4326;POINT(-46.63 -23.55)", Assert.IsType<SpatialValue>(rows[0][0]).ToString());
        Assert.Equal(plain, rows[0][1]);
        Assert.Equal("SRID=4326;POINT(-46.63 -23.55)", rows[1][0]!.ToString());
        Assert.Equal(broken, rows[2][0]);
    }
}
