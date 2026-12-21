using System.Net.Http.Headers;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.CouchDb;

/// <summary>
/// The read-only CouchDB connector against a disposable server (ADR-MDA-034). <c>MDA_TEST_COUCHDB</c> is
/// <c>host:port;user;password</c> of an administrator; the tests create and drop their own database.
/// </summary>
public sealed class CouchDbConnectorTests : IAsyncLifetime
{
    private readonly CouchDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N");
    private string _endpoint = string.Empty;
    private string _user = string.Empty;
    private string _password = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHDB", "CouchDB connector").Split(';');
        (_endpoint, _user, _password) = (parts[0], parts[1], parts[2]);

        using var http = Admin();
        Assert.True((await http.PutAsync(_database, null, Ct)).IsSuccessStatusCode);
        var documents = """{"docs":[{"name":"ana","qty":3,"tags":["a","b"],"meta":{"k":1}},{"name":"bia","qty":7},{"name":"cid","qty":9,"extra":true}]}""";
        Assert.True((await http.PostAsync(_database + "/_bulk_docs", Json(documents), Ct)).IsSuccessStatusCode);
        var index = """{"index":{"fields":["qty"]},"name":"qty_idx","type":"json"}""";
        Assert.True((await http.PostAsync(_database + "/_index", Json(index), Ct)).IsSuccessStatusCode);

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

        using var http = Admin();
        await http.DeleteAsync(_database, Ct);
    }

    private static StringContent Json(string text) => new(text, Encoding.UTF8, "application/json");

    private HttpClient Admin()
    {
        var http = new HttpClient { BaseAddress = new Uri("http://" + _endpoint) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(_user + ":" + _password)));
        return http;
    }

    private ConnectionOptions Options(string? password = null) =>
        new(_endpoint, _database, _user, new SecretLease((password ?? _password).ToCharArray()), false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());

    private static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), 30, true);

    [Fact]
    public async Task TestAsync_ReportsTheServerVersion()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options(), Ct);

        Assert.True(info.IsSuccess, info.Error?.Message);
        Assert.False(string.IsNullOrEmpty(info.Value.ServerVersion));
    }

    [Fact]
    public async Task TestAsync_WithAWrongPassword_FailsAsAuthentication()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options("not-the-password"), Ct);

        Assert.True(info.IsFailure);
        Assert.Equal(MyDataAdministrator.BuildingBlocks.ErrorCategory.Authentication, info.Error!.Category);
    }

    [Fact]
    public async Task Metadata_ListsTheDatabase_ItsFieldsAndIndexes()
    {
        var provider = _connector.MetadataProvider;
        var roots = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        var items = Assert.Single(roots);
        Assert.Equal(_database, items.Name);
        Assert.Equal(DatabaseObjectKind.Table, items.Kind);

        var children = (await provider.GetChildrenAsync(_session!, new MetadataQuery(items.Id, null, null, 100, null), Ct)).Value;
        var fields = children.Where(c => c.Kind == DatabaseObjectKind.Column).Select(c => c.Name).ToArray();
        Assert.Equal("_id", fields[0]);
        Assert.Contains("extra", fields);
        Assert.Contains(children, c => c is { Kind: DatabaseObjectKind.Index, Name: "qty_idx" });
    }

    [Fact]
    public async Task Find_FiltersSortsAndReturnsFieldsAsColumns()
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(
            _session!, Command("{\"find\":\"" + _database + "\",\"filter\":{\"qty\":{\"$gte\":7}},\"sort\":{\"qty\":-1},\"limit\":10}"), null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var set = result.Value.ResultSets[0];
        Assert.Equal("_id", set.Columns[0].Name);
        Assert.Contains("name", set.Columns.Select(c => c.Name));
        var nameIndex = set.Columns.Select(c => c.Name).ToList().IndexOf("name");
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows)
        {
            rows.Add(row);
        }

        Assert.Equal(["cid", "bia"], rows.Select(r => (string)r[nameIndex]!));
    }

    [Fact]
    public async Task Count_ReturnsOneNumber()
    {
        var all = await _connector.QueryExecutor.ExecuteAsync(_session!, Command($$"""{"countDocuments":"{{_database}}"}"""), null, Ct);
        Assert.Equal(3L, (await all.Value.ResultSets[0].Rows.FirstAsync(Ct))[0]);

        var some = await _connector.QueryExecutor.ExecuteAsync(_session!, Command("{\"countDocuments\":\"" + _database + "\",\"filter\":{\"qty\":{\"$lt\":8}}}"), null, Ct);
        Assert.Equal(2L, (await some.Value.ResultSets[0].Rows.FirstAsync(Ct))[0]);
    }

    [Theory]
    [InlineData("""{"insert":"x","documents":[{"a":1}]}""")]
    [InlineData("""{"find":"x","filter":{"$where":"sleep(1000)"}}""")]
    [InlineData("""{"drop":"x"}""")]
    [InlineData("not json")]
    public async Task NothingButReadsRuns(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(text), null, Ct);

        Assert.True(result.IsFailure);
        var count = await _connector.QueryExecutor.ExecuteAsync(_session!, Command($$"""{"countDocuments":"{{_database}}"}"""), null, Ct);
        Assert.Equal(3L, (await count.Value.ResultSets[0].Rows.FirstAsync(Ct))[0]);
    }

    [Fact]
    public async Task BrowsePage_UsesOffsetAndOneExtraRow()
    {
        var columns = new[] { new BrowseColumn("name", false, BrowseValueKind.Text), new BrowseColumn("qty", false, BrowseValueKind.Integer) };
        var built = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(
            CouchDbObjectId.Database(_database), columns, [new BrowseSort("qty", true)],
            [new BrowseFilter("qty", BrowseOperator.Greater, 3L)], 1, null, 0));
        Assert.True(built.IsSuccess, built.Error?.Message);

        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, built.Value, null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in result.Value.ResultSets[0].Rows)
        {
            rows.Add(row);
        }

        Assert.Equal(2, rows.Count);
    }
}
