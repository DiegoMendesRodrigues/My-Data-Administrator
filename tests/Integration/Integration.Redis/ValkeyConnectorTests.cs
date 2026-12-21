using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Redis;

/// <summary>The Valkey connector reuses the Redis one under its own ID (ADR-MDA-029). <c>MDA_TEST_VALKEY</c> is <c>host:port</c> of a server without authentication.</summary>
public sealed class ValkeyConnectorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Valkey_OpensASessionUnderItsOwnId_AndRunsTheReadCommands()
    {
        var endpoint = TestServers.ConnectionString("MDA_TEST_VALKEY", "Valkey connector");
        var connector = new ValkeyConnector(TimeProvider.System);
        var options = new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());

        var info = await connector.ConnectionFactory.TestAsync(options, Ct);
        Assert.True(info.IsSuccess, info.Error?.Message);
        Assert.False(string.IsNullOrEmpty(info.Value.ServerVersion));

        var opened = await connector.ConnectionFactory.OpenAsync(options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        Assert.Equal("valkey", session.Descriptor.ConnectorId.Value);

        var run = await connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand("""{"info":"server"}""", new Dictionary<string, object?>(), 30, true), null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
        Assert.NotEmpty(run.Value.ResultSets);
    }
}
