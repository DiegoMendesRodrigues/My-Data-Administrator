using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.CosmosDb;

/// <summary>
/// The read-only Cosmos DB connector against the emulator or a test account (ADR-MDA-038). <c>MDA_TEST_COSMOSDB</c> is
/// <c>host:port;key</c> (localhost only trusts the emulator certificate); without it the tests are skipped, because the emulator is too
/// heavy and too unstable on Linux for the regular CI job.
/// </summary>
public sealed class CosmosDbConnectorTests : IAsyncLifetime
{
    private readonly CosmosDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N")[..16];
    private string _endpoint = string.Empty;
    private string _key = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Dictionary<string, string> Provider => _endpoint.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
        ? new Dictionary<string, string> { [CosmosDbConnectionFactory.InsecureTlsOption] = "true" }
        : [];

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.OptionalConnectionString("MDA_TEST_COSMOSDB", "Cosmos DB connector").Split(';');
        (_endpoint, _key) = (parts[0], parts[1]);

        using var client = Admin();
        var database = (await client.CreateDatabaseIfNotExistsAsync(_database, cancellationToken: Ct)).Database;
        var container = (await database.CreateContainerIfNotExistsAsync("items", "/name", cancellationToken: Ct)).Container;
        foreach (var (id, name, qty) in new[] { ("1", "ana", 3), ("2", "bia", 7), ("3", "cid", 9) })
        {
            await container.UpsertItemAsync(new { id, name, qty }, new PartitionKey(name), cancellationToken: Ct);
        }

        var opened = await _connector.ConnectionFactory.OpenAsync(Options(), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        if (_endpoint.Length > 0)
        {
            using var client = Admin();
            await client.GetDatabase(_database).DeleteAsync(cancellationToken: Ct);
        }
    }

    private CosmosClient Admin() => new(
        "https://" + _endpoint, _key,
        new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            HttpClientFactory = () => new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => _endpoint.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) }),
        });

    private ConnectionOptions Options() =>
        new(_endpoint, _database, null, new SecretLease(_key.ToCharArray()), false, true, TimeSpan.FromSeconds(30), Provider);

    private static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), 60, true);

    private async Task<List<IReadOnlyList<object?>>> RowsAsync(DatabaseCommand command)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, command, null, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in result.Value.ResultSets[0].Rows)
        {
            rows.Add(row);
        }

        return rows;
    }

    [Fact]
    public async Task Metadata_ListsTheContainerAndItsFields()
    {
        var provider = _connector.MetadataProvider;
        var containers = (await provider.GetChildrenAsync(_session!, new MetadataQuery(CosmosDbObjectId.Database(_database), null, null, 100, null), Ct)).Value;
        var items = Assert.Single(containers);
        var fields = (await provider.GetChildrenAsync(_session!, new MetadataQuery(items.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;

        Assert.Equal("id", fields[0].Name);
        Assert.Contains(fields, f => f.Name == "name");
    }

    [Fact]
    public async Task Select_FiltersByTheContainerNamedInFrom()
    {
        var rows = await RowsAsync(Command("SELECT i.name, i.qty FROM items i WHERE i.qty >= 7 ORDER BY i.qty DESC"));

        Assert.Equal(["cid", "bia"], rows.Select(r => (string)r[0]!));
    }

    [Theory]
    [InlineData("DELETE FROM items")]
    [InlineData("SELECT * FROM items; SELECT 1")]
    public async Task NothingButASelectRuns(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(text), null, Ct);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task BrowsePage_UsesOffsetLimitAndParameters()
    {
        var columns = new[] { new BrowseColumn("id", false, BrowseValueKind.Text), new BrowseColumn("qty", false, BrowseValueKind.Integer) };
        var built = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(
            CosmosDbObjectId.Container(_database, "items"), columns, [new BrowseSort("qty", false)], [new BrowseFilter("qty", BrowseOperator.GreaterOrEqual, 7L)], 1, null, 0));
        Assert.True(built.IsSuccess, built.Error?.Message);

        var rows = await RowsAsync(built.Value);

        Assert.Equal(2, rows.Count);
    }
}
