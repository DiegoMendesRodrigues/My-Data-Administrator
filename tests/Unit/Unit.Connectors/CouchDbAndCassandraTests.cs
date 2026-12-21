using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Connectors.CouchDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The pure parts of the CouchDB and Cassandra connectors (ADR-MDA-034 and 035): guards, addresses and generated commands.</summary>
public sealed class CouchDbAndCassandraTests
{
    [Theory]
    [InlineData("SELECT * FROM t", true)]
    [InlineData("  select a from ks.t where a = 'x;y' ;", true)]
    [InlineData("-- note\nSELECT 1", true)]
    [InlineData("/* c */ SELECT $$a;b$$ FROM t", true)]
    [InlineData("SELECT 1; SELECT 2", false)]
    [InlineData("SELECT 1; DROP TABLE t", false)]
    [InlineData("INSERT INTO t (a) VALUES (1)", false)]
    [InlineData("DROP TABLE t", false)]
    [InlineData("BEGIN BATCH INSERT INTO t (a) VALUES (1) APPLY BATCH", false)]
    [InlineData("", false)]
    [InlineData("SELECT 'open", false)]
    public void Cql_guard_accepts_only_one_select(string text, bool expected) => Assert.Equal(expected, CqlGuard.IsSingleSelect(text));

    [Theory]
    [InlineData("db1:9042,db2", 2)]
    [InlineData("localhost", 1)]
    public void Cassandra_contact_points_are_parsed(string endpoint, int count) =>
        Assert.Equal(count, CassandraConnectionFactory.ParseContactPoints(endpoint).Value.Count);

    [Theory]
    [InlineData("")]
    [InlineData("cassandra://host")]
    [InlineData("user:pw@host")]
    [InlineData("host:99999")]
    public void Cassandra_contact_points_refuse_bad_input(string endpoint) =>
        Assert.True(CassandraConnectionFactory.ParseContactPoints(endpoint).IsFailure);

    [Fact]
    public void Cassandra_browse_page_skips_rows_and_binds_filters()
    {
        var columns = new[] { new BrowseColumn("id", true, BrowseValueKind.Integer), new BrowseColumn("na\"me", false, BrowseValueKind.Text) };
        var built = new CassandraBrowseProvider().BuildPageCommand(new DataPageQuery(
            CassandraObjectId.Table("ks", "items"), columns, [], [new BrowseFilter("id", BrowseOperator.GreaterOrEqual, 5L)], 50, null, 100));

        Assert.True(built.IsSuccess, built.Error?.Message);
        Assert.Equal("SELECT \"id\", \"na\"\"me\" FROM \"ks\".\"items\" WHERE \"id\" >= :p0 LIMIT 151 ALLOW FILTERING", built.Value.Text);
        Assert.Equal(5L, built.Value.Parameters["p0"]);
        Assert.Equal(100L, built.Value.Parameters[CassandraQueryExecutor.SkipParameter]);
    }

    [Fact]
    public void Cassandra_browse_refuses_sorting_and_unsupported_filters()
    {
        var columns = new[] { new BrowseColumn("id", true, BrowseValueKind.Integer) };
        var table = CassandraObjectId.Table("ks", "items");

        Assert.True(new CassandraBrowseProvider().BuildPageCommand(new DataPageQuery(table, columns, [new BrowseSort("id", false)], [], 10, null, 0)).IsFailure);
        Assert.True(new CassandraBrowseProvider().BuildPageCommand(new DataPageQuery(table, columns, [], [new BrowseFilter("id", BrowseOperator.Contains, "1")], 10, null, 0)).IsFailure);
    }

    [Fact]
    public void CouchDb_find_becomes_a_mango_query()
    {
        var command = DocumentCommand.Parse("""{"find":"db","filter":{"qty":{"$gte":7}},"projection":{"name":1,"qty":0},"sort":{"qty":-1},"skip":2,"limit":5}""").Value;

        Assert.Equal("""{"selector":{"qty":{"$gte":7}},"fields":["name"],"sort":[{"qty":"desc"}],"skip":2,"limit":5}""", CouchDbQueryExecutor.BuildMango(command));
    }

    [Theory]
    [InlineData("localhost", "http://localhost:5984/")]
    [InlineData("db.example.com:6984", "http://db.example.com:6984/")]
    public void CouchDb_address_defaults_to_the_standard_port(string endpoint, string expected)
    {
        var options = new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(1), new Dictionary<string, string>());

        Assert.Equal(expected, CouchDbConnectionFactory.BuildAddress(options).Value.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://host")]
    [InlineData("user:pw@host")]
    [InlineData("host/db")]
    public void CouchDb_address_refuses_bad_input(string endpoint)
    {
        var options = new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(1), new Dictionary<string, string>());

        Assert.True(CouchDbConnectionFactory.BuildAddress(options).IsFailure);
    }

    [Theory]
    [InlineData("SELECT * FROM `b`.`s`.`c`", true)]
    [InlineData("WITH x AS (SELECT 1) SELECT * FROM x;", true)]
    [InlineData("SELECT `a;b` FROM c", true)]
    [InlineData("DELETE FROM c", false)]
    [InlineData("UPDATE c SET a = 1", false)]
    [InlineData("SELECT 1; DELETE FROM c", false)]
    [InlineData("INSERT INTO c (KEY, VALUE) VALUES ('a', {})", false)]
    public void Couchbase_accepts_only_one_read(string text, bool expected) =>
        Assert.Equal(expected, SingleReadGuard.IsSingleRead(text, "SELECT", "WITH"));

    [Theory]
    [InlineData("localhost", false, "http://localhost:8091/", "http://localhost:8093/")]
    [InlineData("db.example.com:9000", false, "http://db.example.com:9000/", "http://db.example.com:8093/")]
    [InlineData("db.example.com", true, "https://db.example.com:18091/", "https://db.example.com:18093/")]
    public void Couchbase_addresses_use_the_standard_ports(string endpoint, bool tls, string management, string query)
    {
        var options = new ConnectionOptions(endpoint, null, null, null, false, tls, TimeSpan.FromSeconds(1), new Dictionary<string, string>());

        var addresses = CouchbaseConnectionFactory.BuildAddresses(options);

        Assert.Equal(management, addresses.Value.Management.ToString());
        Assert.Equal(query, addresses.Value.Query.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://host")]
    [InlineData("user:pw@host")]
    [InlineData("host:0")]
    public void Couchbase_address_refuses_bad_input(string endpoint)
    {
        var options = new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(1), new Dictionary<string, string>());

        Assert.True(CouchbaseConnectionFactory.BuildAddresses(options).IsFailure);
    }

    [Fact]
    public void Couchbase_browse_page_uses_parameters_offset_and_the_document_key()
    {
        var columns = new[] { new BrowseColumn("_id", true, BrowseValueKind.Text), new BrowseColumn("na`me", false, BrowseValueKind.Text) };
        var built = new CouchbaseBrowseProvider().BuildPageCommand(new DataPageQuery(
            CouchbaseObjectId.Collection("b", "s", "c"), columns, [new BrowseSort("na`me", true)], [new BrowseFilter("_id", BrowseOperator.Equals, "k1")], 20, null, 40));

        Assert.True(built.IsSuccess, built.Error?.Message);
        Assert.Equal(
            "SELECT META(x).id AS `_id`, x.* FROM `b`.`s`.`c` AS x WHERE META(x).id = $p0 ORDER BY x.`na``me` DESC LIMIT 21 OFFSET 40",
            built.Value.Text);
        Assert.Equal("k1", built.Value.Parameters["p0"]);
    }

    [Fact]
    public void Couchbase_object_ids_round_trip()
    {
        Assert.True(CouchbaseObjectId.TryParseCollection(CouchbaseObjectId.Collection("b/1", "s", "c d"), out var b, out var s, out var c));
        Assert.Equal(("b/1", "s", "c d"), (b, s, c));
        Assert.False(CouchbaseObjectId.TryParseBucket("table/x/y/z", out _));
    }
}
