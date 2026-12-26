using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Connectors.PostgreSql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>Spatial values of PostgreSQL and PostGIS (ADR-MDA-079); the PostGIS test needs the image with the extension.</summary>
public sealed class PostgreSqlSpatialTests : IAsyncLifetime
{
    private readonly PostgreSqlServer _server = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private readonly List<IDatabaseSession> _sessions = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _server.InitializeAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        await _server.DisposeAsync();
    }

    [Fact]
    public async Task NativeGeometricTypes_BecomeShapes()
    {
        var row = Assert.Single(await RowsAsync("""
            SELECT point '(1,2)', lseg '[(0,0),(1,1)]', path '[(0,0),(1,1),(2,0)]', polygon '((0,0),(4,0),(4,4))',
                   box '(2,2),(0,0)', circle '<(0,0),1>', line '{1,-1,0}', NULL::point
            """));

        Assert.Equal("POINT(1 2)", row[0]!.ToString());
        Assert.Equal("LINESTRING(0 0,1 1)", row[1]!.ToString());
        Assert.Equal("LINESTRING(0 0,1 1,2 0)", row[2]!.ToString());
        Assert.Equal("POLYGON((0 0,4 0,4 4,0 0))", row[3]!.ToString());
        Assert.Equal(GeometryKind.Polygon, Assert.IsType<SpatialValue>(row[4]).Shape!.Geometry.Kind);
        Assert.True(Assert.IsType<SpatialValue>(row[5]).IsApproximate);
        Assert.IsNotType<SpatialValue>(row[6]);
        Assert.Null(row[7]);
    }

    [Fact]
    public async Task PostGisValues_AreReadAndReprojectedByTheServer()
    {
        // The extension lives outside the search path, so the functions must be called with its schema.
        await _server.SeedAsync("""
            CREATE SCHEMA gis;
            CREATE EXTENSION postgis SCHEMA gis;
            CREATE TABLE places (id int PRIMARY KEY, shape gis.geometry, spot gis.geography);
            INSERT INTO places VALUES (1, gis.ST_GeomFromText('POINT(333000 7394000)', 31983), gis.ST_GeogFromText('SRID=4326;POINT(-46.63 -23.55)')), (2, NULL, NULL);
            """);

        var rows = await RowsAsync("SELECT shape, spot FROM places ORDER BY id");

        var utm = Assert.IsType<SpatialValue>(rows[0][0]);
        Assert.Equal(31983, utm.Srid);
        Assert.Equal("SRID=4326;POINT(-46.63 -23.55)", rows[0][1]!.ToString());
        Assert.Null(rows[1][0]);

        var reprojector = _connector.SpatialReprojector!;
        var location = (string)Assert.Single(await RowsAsync(reprojector.BuildLocateCommand()))[0]!;
        Assert.Equal("gis", location);
        var reprojected = Assert.Single(await RowsAsync(reprojector.BuildReprojectCommand(location, utm.Srid, [utm.Wkb])));
        var (x, y) = Wkb.TryRead((byte[])reprojected[1]!)!.Geometry.Vertices().Single();
        Assert.InRange(x, -47, -46);
        Assert.InRange(y, -24, -23);
    }

    private Task<List<IReadOnlyList<object?>>> RowsAsync(string sql) =>
        RowsAsync(new DatabaseCommand(sql, new Dictionary<string, object?>(), 30, false));

    private async Task<List<IReadOnlyList<object?>>> RowsAsync(DatabaseCommand command)
    {
        var session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(), Ct)).Value;
        _sessions.Add(session);
        var result = await _connector.QueryExecutor.ExecuteAsync(session, command, null, Ct);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in result.Value.ResultSets.Single().Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }
}
