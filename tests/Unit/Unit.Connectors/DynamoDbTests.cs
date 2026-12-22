using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Connectors.DynamoDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The pure parts of the DynamoDB connector (ADR-MDA-037): addresses, generated PartiQL and value conversion.</summary>
public sealed class DynamoDbTests
{
    [Theory]
    [InlineData("sa-east-1", "sa-east-1", null)]
    [InlineData("us-east-1", "us-east-1", null)]
    [InlineData("localhost:8000", "us-east-1", "http://localhost:8000/")]
    [InlineData("localhost", "us-east-1", "http://localhost:8000/")]
    [InlineData("dynamo.internal:9000", "us-east-1", "http://dynamo.internal:9000/")]
    public void Address_is_a_region_or_a_local_endpoint(string endpoint, string region, string? url)
    {
        var parsed = DynamoDbConnectionFactory.ParseAddress(endpoint, null);

        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(region, parsed.Value.Region);
        Assert.Equal(url, parsed.Value.ServiceUrl?.ToString());
    }

    [Fact]
    public void The_region_option_applies_to_a_local_endpoint()
    {
        Assert.Equal("https", DynamoDbConnectionFactory.ParseAddress("db.example.com:8000", null, requireTls: true).Value.ServiceUrl!.Scheme);
        Assert.Equal("http", DynamoDbConnectionFactory.ParseAddress("localhost:8000", null, requireTls: true).Value.ServiceUrl!.Scheme);
        var parsed = DynamoDbConnectionFactory.ParseAddress("localhost:8000", new Dictionary<string, string> { ["region"] = "eu-west-1" });

        Assert.Equal("eu-west-1", parsed.Value.Region);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://dynamodb.us-east-1.amazonaws.com")]
    [InlineData("AKIA:secret@host")]
    [InlineData("host:0")]
    [InlineData("SA_EAST")]
    public void Address_refuses_bad_input(string endpoint) =>
        Assert.True(DynamoDbConnectionFactory.ParseAddress(endpoint, null).IsFailure);

    [Fact]
    public void Browse_page_binds_filters_and_asks_for_the_page_plus_one()
    {
        var columns = new[] { new BrowseColumn("id", false, BrowseValueKind.Decimal), new BrowseColumn("na\"me", false, BrowseValueKind.Text) };
        var built = new DynamoDbBrowseProvider().BuildPageCommand(new DataPageQuery(
            DynamoDbObjectId.Table("t 1"), columns, [], [new BrowseFilter("id", BrowseOperator.Greater, 5L), new BrowseFilter("na\"me", BrowseOperator.StartsWith, "a")], 20, null, 40));

        Assert.True(built.IsSuccess, built.Error?.Message);
        Assert.Equal("SELECT * FROM \"t 1\" WHERE \"id\" > ? AND begins_with(\"na\"\"me\", ?)", built.Value.Text);
        Assert.Equal(5L, built.Value.Parameters["p0"]);
        Assert.Equal("a", built.Value.Parameters["p1"]);
        Assert.Equal(40L, built.Value.Parameters[DynamoDbQueryExecutor.SkipParameter]);
        Assert.Equal(21L, built.Value.Parameters[DynamoDbQueryExecutor.TakeParameter]);
    }

    [Fact]
    public void Browse_refuses_sorting_and_unknown_attributes()
    {
        var columns = new[] { new BrowseColumn("id", false, BrowseValueKind.Decimal) };
        var table = DynamoDbObjectId.Table("t");

        Assert.True(new DynamoDbBrowseProvider().BuildPageCommand(new DataPageQuery(table, columns, [new BrowseSort("id", false)], [], 10, null, 0)).IsFailure);
        Assert.True(new DynamoDbBrowseProvider().BuildPageCommand(new DataPageQuery(table, columns, [], [new BrowseFilter("zzz", BrowseOperator.Equals, 1L)], 10, null, 0)).IsFailure);
    }

    [Theory]
    [InlineData("SELECT * FROM \"t\"", true)]
    [InlineData("SELECT * FROM \"t\" WHERE \"a;b\" = ?;", true)]
    [InlineData("INSERT INTO \"t\" VALUE {'id': 1}", false)]
    [InlineData("DELETE FROM \"t\" WHERE \"id\" = 1", false)]
    [InlineData("SELECT * FROM \"t\"; DELETE FROM \"t\" WHERE \"id\" = 1", false)]
    public void Only_one_select_passes_the_guard(string text, bool expected) =>
        Assert.Equal(expected, SingleReadGuard.IsSingleRead(text, "SELECT"));

    [Fact]
    public void Values_are_shown_as_scalars_or_json()
    {
        Assert.Equal("ana", DynamoDbValues.ToDisplay(new AttributeValue { S = "ana" }));
        Assert.Equal(3.5m, DynamoDbValues.ToDisplay(new AttributeValue { N = "3.5" }));
        Assert.Equal(true, DynamoDbValues.ToDisplay(new AttributeValue { BOOL = true }));
        Assert.Null(DynamoDbValues.ToDisplay(new AttributeValue { NULL = true }));
        Assert.Equal("""["x","y"]""", DynamoDbValues.ToDisplay(new AttributeValue { SS = ["x", "y"] }));
        Assert.Equal(
            """{"a":1,"b":["z"]}""",
            DynamoDbValues.ToDisplay(new AttributeValue
            {
                IsMSet = true,
                M = new Dictionary<string, AttributeValue> { ["a"] = new() { N = "1" }, ["b"] = new() { IsLSet = true, L = [new() { S = "z" }] } },
            }));
    }

    [Fact]
    public void Filter_values_become_typed_attributes()
    {
        Assert.Equal("7", DynamoDbValues.FromParameter(7L).N);
        Assert.Equal("abc", DynamoDbValues.FromParameter("abc").S);
        Assert.True(DynamoDbValues.FromParameter(true).BOOL);
    }

    [Fact]
    public void Columns_follow_the_first_appearance_and_mixed_types_become_text()
    {
        var items = new List<Dictionary<string, AttributeValue>>
        {
            new() { ["id"] = new() { N = "1" }, ["v"] = new() { S = "a" } },
            new() { ["id"] = new() { N = "2" }, ["v"] = new() { N = "3" }, ["extra"] = new() { BOOL = true } },
        };

        var columns = DynamoDbQueryExecutor.ColumnsOf(items);

        Assert.Equal(["id", "v", "extra"], columns.Select(c => c.Name));
        Assert.Equal(typeof(decimal), columns[0].ClrType);
        Assert.Equal(typeof(string), columns[1].ClrType);
        Assert.Equal(typeof(bool), columns[2].ClrType);
    }

    [Theory]
    [InlineData("myaccount.documents.azure.com", "https://myaccount.documents.azure.com/")]
    [InlineData("localhost:8081", "https://localhost:8081/")]
    public void Cosmos_address_is_always_https(string endpoint, string expected) =>
        Assert.Equal(expected, CosmosDbConnectionFactory.BuildAddress(endpoint).Value.ToString());

    [Theory]
    [InlineData("")]
    [InlineData("https://myaccount.documents.azure.com")]
    [InlineData("AccountKey=abc@host")]
    [InlineData("host:99999")]
    public void Cosmos_address_refuses_bad_input(string endpoint) =>
        Assert.True(CosmosDbConnectionFactory.BuildAddress(endpoint).IsFailure);

    [Theory]
    [InlineData("SELECT * FROM items i WHERE i.a = 1", "items")]
    [InlineData("select c.id from Orders as c", "Orders")]
    [InlineData("SELECT VALUE COUNT(1) FROM events e", "events")]
    public void Cosmos_container_is_the_identifier_after_from(string text, string expected) =>
        Assert.Equal(expected, CosmosDbQueryExecutor.ContainerOf(text));

    [Fact]
    public void Cosmos_browse_page_projects_columns_and_binds_filters()
    {
        var columns = new[] { new BrowseColumn("id", false, BrowseValueKind.Text), new BrowseColumn("na\"me", false, BrowseValueKind.Text) };
        var built = new CosmosDbBrowseProvider().BuildPageCommand(new DataPageQuery(
            CosmosDbObjectId.Container("db", "items"), columns, [new BrowseSort("id", true)], [new BrowseFilter("na\"me", BrowseOperator.Contains, "x")], 20, null, 40));

        Assert.True(built.IsSuccess, built.Error?.Message);
        Assert.Equal(
            "SELECT c[\"id\"], c[\"na\\\"me\"] FROM c WHERE CONTAINS(c[\"na\\\"me\"], @p0, true) ORDER BY c[\"id\"] DESC OFFSET 40 LIMIT 21",
            built.Value.Text);
        Assert.Equal("items", built.Value.Parameters[CosmosDbQueryExecutor.ContainerParameter]);
        Assert.Equal("x", built.Value.Parameters["p0"]);
    }

    [Fact]
    public async Task Cosmos_insecure_tls_is_only_accepted_for_localhost()
    {
        var options = new ConnectionOptions(
            "myaccount.documents.azure.com", "db", null, new MyDataAdministrator.Security.SecretLease("key".ToCharArray()), false, true,
            TimeSpan.FromSeconds(1), new Dictionary<string, string> { [CosmosDbConnectionFactory.InsecureTlsOption] = "true" });

        var opened = await new CosmosDbConnector(TimeProvider.System).ConnectionFactory.OpenAsync(options, TestContext.Current.CancellationToken);

        Assert.True(opened.IsFailure);
        Assert.Equal("cosmosdb.insecure_only_local", opened.Error!.Code);
    }

    [Fact]
    public void Cosmos_client_is_created_in_gateway_mode_without_a_native_component()
    {
        // Runs on Windows and on the Ubuntu job of the CI: creating the client must not load the native query library.
        var options = new ConnectionOptions(
            "myaccount.documents.azure.com", "db", null,
            new MyDataAdministrator.Security.SecretLease(Convert.ToBase64String(new byte[64]).ToCharArray()), false, true, TimeSpan.FromSeconds(1), new Dictionary<string, string>());

        using var client = CosmosDbConnectionFactory.CreateClient(options).Value;

        Assert.Equal(Microsoft.Azure.Cosmos.ConnectionMode.Gateway, client.ClientOptions.ConnectionMode);
    }
}
