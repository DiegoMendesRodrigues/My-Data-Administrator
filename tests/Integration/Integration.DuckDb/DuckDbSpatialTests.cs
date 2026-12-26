using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DuckDb;

namespace MyDataAdministrator.IntegrationTests.DuckDb;

/// <summary>
/// The driver does not read <c>GEOMETRY</c> (ADR-MDA-079, DuckDB is not supported for shapes): the query fails with an error, or
/// gives a text, and the session stays usable.
/// </summary>
public sealed class DuckDbSpatialTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Geometry_DoesNotBreakTheSession()
    {
        var connector = new DuckDbConnector(TimeProvider.System);
        var options = new ConnectionOptions(":memory:", null, null, null, false, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        await using var session = (await connector.ConnectionFactory.OpenAsync(options, Ct)).Value;

        var geometry = await RunAsync("SELECT 'POINT(1 2)'::GEOMETRY");
        var after = await RunAsync("SELECT 1");

        Assert.True(geometry.IsFailure, "The driver now reads GEOMETRY: the shapes can be drawn and the documentation must change.");
        Assert.True(after.IsSuccess, after.Error?.ToString());

        Task<BuildingBlocks.Result<QueryExecutionResult>> RunAsync(string sql) => connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 30, false), null, Ct);
    }
}
