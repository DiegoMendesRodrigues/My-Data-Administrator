using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Couchbase;

/// <summary>
/// The read-only Couchbase connector against a disposable server (ADR-MDA-036). <c>MDA_TEST_COUCHBASE</c> is
/// <c>host;user;password</c> of an administrator on a cluster that has the bucket <c>mda</c>; each test class run creates and drops its own scope.
/// </summary>
public sealed class CouchbaseConnectorTests : IAsyncLifetime
{
    private const string Bucket = "mda";

    private readonly CouchbaseConnector _connector = new(TimeProvider.System);
    private readonly string _scope = "s" + Guid.NewGuid().ToString("N")[..12];
    private string _host = string.Empty;
    private string _user = string.Empty;
    private string _password = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Keyspace => $"`{Bucket}`.`{_scope}`.`items`";

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHBASE", "Couchbase connector").Split(';');
        (_host, _user, _password) = (parts[0], parts[1], parts[2]);

        using var management = Http(8091);
        Assert.True((await management.PostAsync($"pools/default/buckets/{Bucket}/scopes", Form("name", _scope), Ct)).IsSuccessStatusCode);
        Assert.True((await management.PostAsync($"pools/default/buckets/{Bucket}/scopes/{_scope}/collections", Form("name", "items"), Ct)).IsSuccessStatusCode);

        // The collection takes a moment to be visible to the query service, and so does its index.
        await Retry(async () => (string?)await Statement($"CREATE PRIMARY INDEX ON {Keyspace}"));
        await Retry(async () => (string?)await Statement(
            $"INSERT INTO {Keyspace} (KEY, VALUE) VALUES ('a', {{\"name\":\"ana\",\"qty\":3,\"tags\":[\"x\"]}}), ('b', {{\"name\":\"bia\",\"qty\":7}}), ('c', {{\"name\":\"cid\",\"qty\":9,\"extra\":true}})"));
        await Retry(async () => (await Statement($"SELECT COUNT(*) AS n FROM {Keyspace} USE KEYS ['a','b','c']")).Replace(" ", string.Empty, StringComparison.Ordinal).Contains("\"n\":3", StringComparison.Ordinal) ? string.Empty : null);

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

        using var management = Http(8091);
        await management.DeleteAsync($"pools/default/buckets/{Bucket}/scopes/{_scope}", Ct);
    }

    private static FormUrlEncodedContent Form(string key, string value) => new([new KeyValuePair<string, string>(key, value)]);

    private HttpClient Http(int port)
    {
        var http = new HttpClient { BaseAddress = new Uri($"http://{_host}:{port}/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(_user + ":" + _password)));
        return http;
    }

    /// <summary>Runs a statement with the administrator, outside the connector (which only reads).</summary>
    private async Task<string> Statement(string text)
    {
        using var query = Http(8093);
        using var content = new StringContent(JsonSerializer.Serialize(new { statement = text }), Encoding.UTF8, "application/json");
        using var response = await query.PostAsync("query/service", content, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        return response.IsSuccessStatusCode && !body.Contains("\"errors\"", StringComparison.Ordinal) ? body : throw new InvalidOperationException(body);
    }

    private static async Task Retry(Func<Task<string?>> action)
    {
        var last = "no answer";
        for (var attempt = 0; attempt < 45; attempt++)
        {
            try
            {
                if (await action() is not null)
                {
                    return;
                }

                last = "the condition was not met yet";
            }
            catch (InvalidOperationException ex)
            {
                last = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            }

            await Task.Delay(1000, Ct);
        }

        Assert.Fail("The Couchbase cluster did not get ready for the test. Last answer: " + last);
    }

    private ConnectionOptions Options(string? password = null) =>
        new(_host, Bucket, _user, new SecretLease((password ?? _password).ToCharArray()), false, false, TimeSpan.FromSeconds(15), new Dictionary<string, string>());

    private static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), 60, true);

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
    public async Task TestAsync_WithAWrongPassword_FailsAsAuthentication()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options("not-the-password"), Ct);

        Assert.True(info.IsFailure);
        Assert.Equal(ErrorCategory.Authentication, info.Error!.Category);
    }

    [Fact]
    public async Task Metadata_ListsBucketScopeCollection_AndInferredFields()
    {
        var provider = _connector.MetadataProvider;
        var buckets = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        var bucket = Assert.Single(buckets);
        Assert.Equal(Bucket, bucket.Name);

        var scopes = (await provider.GetChildrenAsync(_session!, new MetadataQuery(bucket.Id, null, null, 100, null), Ct)).Value;
        var scope = Assert.Single(scopes, s => s.Name == _scope);

        var collections = (await provider.GetChildrenAsync(_session!, new MetadataQuery(scope.Id, null, null, 100, null), Ct)).Value;
        var items = Assert.Single(collections);
        Assert.Equal(DatabaseObjectKind.Table, items.Kind);

        var fields = (await provider.GetChildrenAsync(_session!, new MetadataQuery(items.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;
        Assert.Equal("_id", fields[0].Name);
        Assert.Contains(fields, f => f.Name == "extra");
    }

    [Fact]
    public async Task Select_ReturnsFieldsAsColumns()
    {
        var (columns, rows) = await RunAsync(Command($"SELECT name, qty FROM {Keyspace} WHERE qty >= 7 ORDER BY qty DESC"));

        Assert.Equal(["name", "qty"], columns.Select(c => c.Name));
        Assert.Equal(["cid", "bia"], rows.Select(r => (string)r[0]!));
    }

    [Fact]
    public async Task SelectRaw_ReturnsOneValueColumn()
    {
        var (columns, rows) = await RunAsync(Command($"SELECT RAW qty FROM {Keyspace} ORDER BY qty"));

        Assert.Equal("value", Assert.Single(columns).Name);
        Assert.Equal(3, rows.Count);
    }

    [Theory]
    [InlineData("DELETE FROM {0}")]
    [InlineData("UPDATE {0} SET qty = 0")]
    [InlineData("DROP COLLECTION {0}")]
    [InlineData("SELECT 1; DELETE FROM {0}")]
    public async Task NothingButASelectRuns(string template)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Keyspace)), null, Ct);

        Assert.True(result.IsFailure);
        var (_, rows) = await RunAsync(Command($"SELECT RAW qty FROM {Keyspace}"));
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public async Task BrowsePage_UsesOffsetAndOneExtraRow_AndTypedFilters()
    {
        var columns = new[] { new BrowseColumn("_id", true, BrowseValueKind.Text), new BrowseColumn("name", false, BrowseValueKind.Text), new BrowseColumn("qty", false, BrowseValueKind.Integer) };
        var table = CouchbaseObjectId.Collection(Bucket, _scope, "items");

        var built = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(table, columns, [], [new BrowseFilter("qty", BrowseOperator.Greater, 3L)], 1, null, 0));
        Assert.True(built.IsSuccess, built.Error?.Message);

        var (_, rows) = await RunAsync(built.Value);

        Assert.Equal(2, rows.Count);
    }
}
