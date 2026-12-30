using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Cassandra;

/// <summary>
/// The read-only Cassandra connector against a disposable node (ADR-MDA-035). <c>MDA_TEST_CASSANDRA</c> is the address of a node
/// without authentication (<c>host:port</c>); the tests create and drop their own keyspace.
/// </summary>
public sealed class CassandraConnectorTests : IAsyncLifetime
{
    private readonly CassandraConnector _connector = new(TimeProvider.System);
    private readonly string _keyspace = "mda_" + Guid.NewGuid().ToString("N")[..16];
    private string _endpoint = string.Empty;
    private string _user = string.Empty;
    private string _password = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var server = TestServers.ConnectionString("MDA_TEST_CASSANDRA", "Cassandra connector").Split(';');
        (_endpoint, _user, _password) = (server[0], server[1], server[2]);
        var parts = _endpoint.Split(':');
        using var cluster = Cluster.Builder().AddContactPoint(parts[0]).WithPort(int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)).WithCredentials(_user, _password).Build();
        var driver = await cluster.ConnectAsync();
        await driver.ExecuteAsync(new SimpleStatement($"CREATE KEYSPACE {_keyspace} WITH replication = {{'class':'SimpleStrategy','replication_factor':1}}"));
        await driver.ExecuteAsync(new SimpleStatement($"CREATE TABLE {_keyspace}.items (id int PRIMARY KEY, name text, qty bigint, tags set<text>)"));
        await driver.ExecuteAsync(new SimpleStatement($"INSERT INTO {_keyspace}.items (id, name, qty, tags) VALUES (1, 'ana', 3, {{'a','b'}})"));
        await driver.ExecuteAsync(new SimpleStatement($"INSERT INTO {_keyspace}.items (id, name, qty) VALUES (2, 'bia', 7)"));
        await driver.ExecuteAsync(new SimpleStatement($"INSERT INTO {_keyspace}.items (id, name, qty) VALUES (3, 'cid', 9)"));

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

        var parts = _endpoint.Split(':');
        using var cluster = Cluster.Builder().AddContactPoint(parts[0]).WithPort(int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)).WithCredentials(_user, _password).Build();
        var driver = await cluster.ConnectAsync();
        await driver.ExecuteAsync(new SimpleStatement($"DROP KEYSPACE IF EXISTS {_keyspace}"));
    }

    private ConnectionOptions Options() =>
        new(_endpoint, _keyspace, _user, new SecretLease(_password.ToCharArray()), false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>());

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
    public async Task TestAsync_ReportsTheServerVersion()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options(), Ct);

        Assert.True(info.IsSuccess, info.Error?.Message);
        Assert.False(string.IsNullOrEmpty(info.Value.ServerVersion));
    }

    [Fact]
    public async Task Metadata_ListsTheKeyspace_TheTable_AndItsColumns()
    {
        var provider = _connector.MetadataProvider;
        var roots = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        var keyspace = Assert.Single(roots);
        Assert.Equal(_keyspace, keyspace.Name);

        var tables = (await provider.GetChildrenAsync(_session!, new MetadataQuery(keyspace.Id, null, null, 100, null), Ct)).Value;
        var items = Assert.Single(tables);
        Assert.Equal(DatabaseObjectKind.Table, items.Kind);

        var columns = (await provider.GetChildrenAsync(_session!, new MetadataQuery(items.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;
        Assert.Contains(columns, c => c.Name == "id" && c.Properties.TryGetValue("key", out var key) && key == "true");
        Assert.Contains(columns, c => c.Name == "name" && !c.Properties.ContainsKey("key"));
    }

    [Fact]
    public async Task Select_ReturnsColumnsAndRows_WithCollectionsAsJson()
    {
        var (columns, rows) = await RunAsync(Command($"SELECT id, name, qty, tags FROM {_keyspace}.items WHERE id = 1"));

        Assert.Equal(["id", "name", "qty", "tags"], columns.Select(c => c.Name));
        var row = Assert.Single(rows);
        Assert.Equal(1, row[0]);
        Assert.Equal("ana", row[1]);
        Assert.Equal(3L, row[2]);
        Assert.Equal("""["a","b"]""", row[3]);
    }

    [Theory]
    [InlineData("INSERT INTO items (id, name) VALUES (9, 'x')")]
    [InlineData("DROP TABLE items")]
    [InlineData("SELECT 1; DROP TABLE items")]
    [InlineData("TRUNCATE items")]
    public async Task NothingButASelectRuns(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(text), null, Ct);

        Assert.True(result.IsFailure);
        var (_, rows) = await RunAsync(Command($"SELECT id FROM {_keyspace}.items"));
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public async Task BrowsePage_UsesSkipAndOneExtraRow_AndTypedFilters()
    {
        var columns = new[] { new BrowseColumn("id", true, BrowseValueKind.Integer), new BrowseColumn("name", false, BrowseValueKind.Text), new BrowseColumn("qty", false, BrowseValueKind.Integer) };
        var table = CassandraObjectId.Table(_keyspace, "items");

        var built = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(table, columns, [], [], 1, null, 1));
        Assert.True(built.IsSuccess, built.Error?.Message);
        var (_, rows) = await RunAsync(built.Value);
        Assert.Equal(2, rows.Count);

        var filtered = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(table, columns, [], [new BrowseFilter("qty", BrowseOperator.GreaterOrEqual, 7L)], 10, null, 0));
        Assert.True(filtered.IsSuccess, filtered.Error?.Message);
        var (_, matched) = await RunAsync(filtered.Value);
        Assert.Equal(2, matched.Count);
    }
}
