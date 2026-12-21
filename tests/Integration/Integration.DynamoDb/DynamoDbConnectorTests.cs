using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DynamoDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.DynamoDb;

/// <summary>
/// The read-only DynamoDB connector against DynamoDB Local (ADR-MDA-037). <c>MDA_TEST_DYNAMODB</c> is <c>host:port</c>; the tests
/// create and delete their own table.
/// </summary>
public sealed class DynamoDbConnectorTests : IAsyncLifetime
{
    private readonly DynamoDbConnector _connector = new(TimeProvider.System);
    private readonly string _table = "mda_" + Guid.NewGuid().ToString("N")[..16];
    private string _endpoint = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AmazonDynamoDBClient Admin() => new(
        new BasicAWSCredentials("local", "local"), new AmazonDynamoDBConfig { ServiceURL = "http://" + _endpoint, AuthenticationRegion = "us-east-1" });

    public async ValueTask InitializeAsync()
    {
        _endpoint = TestServers.ConnectionString("MDA_TEST_DYNAMODB", "DynamoDB connector");
        using var client = Admin();
        await client.CreateTableAsync(new CreateTableRequest
        {
            TableName = _table,
            KeySchema = [new KeySchemaElement("id", KeyType.HASH)],
            AttributeDefinitions = [new AttributeDefinition("id", ScalarAttributeType.N)],
            BillingMode = BillingMode.PAY_PER_REQUEST,
        }, Ct);
        foreach (var (id, name, qty) in new[] { (1, "ana", 3), (2, "bia", 7), (3, "cid", 9) })
        {
            await client.PutItemAsync(_table, new Dictionary<string, AttributeValue>
            {
                ["id"] = new() { N = id.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                ["name"] = new() { S = name },
                ["qty"] = new() { N = qty.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                ["tags"] = new() { SS = ["x", "y"] },
            }, Ct);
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

        using var client = Admin();
        await client.DeleteTableAsync(_table, Ct);
    }

    private ConnectionOptions Options() =>
        new(_endpoint, null, null, null, false, false, TimeSpan.FromSeconds(15), new Dictionary<string, string>());

    private static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), 30, true);

    private async Task<(IReadOnlyList<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows)> RunAsync(DatabaseCommand command)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, command, null, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        var set = result.Value.ResultSets[0];
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows)
        {
            rows.Add(row);
        }

        return (set.Columns, rows);
    }

    [Fact]
    public async Task TestAsync_Succeeds()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options(), Ct);

        Assert.True(info.IsSuccess, info.Error?.Message);
    }

    [Fact]
    public async Task Metadata_ListsTheTable_ItsKeyAndTheSampledAttributes()
    {
        var provider = _connector.MetadataProvider;
        var tables = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        var table = Assert.Single(tables, t => t.Name == _table);

        var columns = (await provider.GetChildrenAsync(_session!, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;

        Assert.Equal("id", columns[0].Name);
        Assert.Equal("decimal", columns[0].DataType);
        Assert.Contains(columns, c => c.Name == "tags");
    }

    [Fact]
    public async Task Select_ReturnsAttributesAsColumns()
    {
        var (columns, rows) = await RunAsync(Command($"SELECT \"id\", \"name\", \"qty\" FROM \"{_table}\" WHERE \"id\" = 2"));

        // The service does not promise the order of the attributes of an item.
        var names = columns.Select(c => c.Name).ToList();
        Assert.Equal(["id", "name", "qty"], names.Order(StringComparer.Ordinal));
        var row = Assert.Single(rows);
        Assert.Equal(2m, row[names.IndexOf("id")]);
        Assert.Equal("bia", row[names.IndexOf("name")]);
    }

    [Theory]
    [InlineData("DELETE FROM \"{0}\" WHERE \"id\" = 1")]
    [InlineData("UPDATE \"{0}\" SET qty = 0 WHERE \"id\" = 1")]
    [InlineData("INSERT INTO \"{0}\" VALUE {{'id': 9}}")]
    [InlineData("SELECT * FROM \"{0}\"; DELETE FROM \"{0}\" WHERE \"id\" = 1")]
    public async Task NothingButASelectRuns(string template)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, _table)), null, Ct);

        Assert.True(result.IsFailure);
        var (_, rows) = await RunAsync(Command($"SELECT * FROM \"{_table}\""));
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public async Task BrowsePage_SkipsAndStopsAfterTheExtraRow_AndBindsFilters()
    {
        var columns = new[] { new BrowseColumn("id", false, BrowseValueKind.Decimal), new BrowseColumn("qty", false, BrowseValueKind.Decimal) };
        var table = DynamoDbObjectId.Table(_table);

        var paged = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(table, columns, [], [], 1, null, 1));
        Assert.True(paged.IsSuccess, paged.Error?.Message);
        var (_, page) = await RunAsync(paged.Value);
        Assert.Equal(2, page.Count);

        var filtered = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(table, columns, [], [new BrowseFilter("qty", BrowseOperator.GreaterOrEqual, 7L)], 10, null, 0));
        Assert.True(filtered.IsSuccess, filtered.Error?.Message);
        var (_, matched) = await RunAsync(filtered.Value);
        Assert.Equal(2, matched.Count);
    }
}
