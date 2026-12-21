using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;

namespace MyDataAdministrator.IntegrationTests.MongoDb;

/// <summary>
/// The FerretDB connector reuses the MongoDB one under its own ID (ADR-MDA-029). <c>MDA_TEST_FERRETDB</c> is <c>host:port</c> of a
/// server without authentication; without it the test is skipped (the container is started on a best-effort basis in the CI).
/// </summary>
public sealed class FerretDbConnectorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FerretDb_OpensASessionUnderItsOwnId_AndRunsAFind()
    {
        var endpoint = Environment.GetEnvironmentVariable("MDA_TEST_FERRETDB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(endpoint), "MDA_TEST_FERRETDB is not set: no FerretDB server.");
        var connector = new FerretDbConnector(TimeProvider.System);
        var options = new ConnectionOptions(endpoint!, "mda_ferret", null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());

        var opened = await connector.ConnectionFactory.OpenAsync(options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        Assert.Equal("ferretdb", session.Descriptor.ConnectorId.Value);

        var run = await connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("""{"countDocuments":"items","database":"mda_ferret"}""", new Dictionary<string, object?>(), 30, true), null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
    }
}
