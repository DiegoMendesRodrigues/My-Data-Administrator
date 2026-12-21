using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>Reverse engineering of a PostgreSQL database (RF-MDA-040, ADR-MDA-025), against a disposable database.</summary>
public sealed class PostgreSqlSchemaReaderTests : IAsyncLifetime
{
    private readonly PostgreSqlServer _server = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _server.InitializeAsync();
        await _server.SeedAsync("""
            CREATE SCHEMA sales;
            CREATE TABLE sales.customers (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                email text NOT NULL UNIQUE,
                city varchar(80) DEFAULT 'Recife',
                score numeric(10,2) CONSTRAINT ck_score CHECK (score >= 0),
                created timestamptz NOT NULL DEFAULT now());
            CREATE TABLE sales.orders (
                id integer NOT NULL,
                line serial NOT NULL,
                customer_id bigint NOT NULL,
                ref_email text,
                tags text[],
                PRIMARY KEY (id, line),
                CONSTRAINT fk_orders_customer FOREIGN KEY (customer_id) REFERENCES sales.customers (id) ON DELETE CASCADE ON UPDATE RESTRICT);
            CREATE INDEX ix_orders_customer ON sales.orders (customer_id, line DESC);
            CREATE UNIQUE INDEX ux_orders_ref ON sales.orders (ref_email) WHERE ref_email IS NOT NULL;
            CREATE INDEX ix_orders_expr ON sales.orders (lower(ref_email));
            CREATE VIEW sales.v_customers AS SELECT email FROM sales.customers;
            """);
        _session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(readOnly: true), Ct)).Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        await _server.DisposeAsync();
    }

    private async Task<SchemaSnapshot> ReadAsync(string? schema = null)
    {
        var result = await _connector.SchemaReader.ReadAsync(_session!, schema, Ct);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        return result.Value;
    }

    [Fact]
    public async Task ReadsTheTablesOfTheSchema_WithoutViews()
    {
        var snapshot = await ReadAsync("sales");

        Assert.Equal("postgresql", snapshot.Dialect);
        Assert.Equal(_server.Database, snapshot.DatabaseName);
        Assert.Equal(["customers", "orders"], snapshot.Tables.Select(t => t.Name));
        Assert.All(snapshot.Tables, t => Assert.Equal("sales", t.Schema));
    }

    [Fact]
    public async Task WithoutAFilter_ReadsEveryUserSchema_AndNeverTheCatalogs()
    {
        var snapshot = await ReadAsync();

        Assert.All(snapshot.Tables, t => Assert.DoesNotContain(t.Schema!, new[] { "pg_catalog", "information_schema" }));
        Assert.Contains(snapshot.Tables, t => t.Name == "customers");
    }

    [Fact]
    public async Task Columns_CarryTypesDefaultsIdentityAndPortableTypes()
    {
        var customers = (await ReadAsync("sales")).Tables.Single(t => t.Name == "customers");

        var id = customers.Columns[0];
        Assert.True(id.IsIdentity);
        Assert.Equal(AdminColumnType.BigInteger, id.PortableType);
        var city = customers.Columns.Single(c => c.Name == "city");
        Assert.Equal("character varying(80)", city.NativeType);
        Assert.Equal(80, city.Length);
        Assert.Contains("Recife", city.DefaultValue, StringComparison.Ordinal);
        var score = customers.Columns.Single(c => c.Name == "score");
        Assert.Equal((AdminColumnType.Decimal, 10, 2), (score.PortableType, score.Precision, score.Scale));
        var created = customers.Columns.Single(c => c.Name == "created");
        Assert.Equal(AdminColumnType.DateTimeOffset, created.PortableType);
        Assert.False(created.IsNullable);
    }

    [Fact]
    public async Task ASerialColumn_IsIdentityWithoutADefault_AndAnArrayHasNoPortableType()
    {
        var orders = (await ReadAsync("sales")).Tables.Single(t => t.Name == "orders");

        var line = orders.Columns.Single(c => c.Name == "line");
        Assert.True(line.IsIdentity);
        Assert.Null(line.DefaultValue);
        var tags = orders.Columns.Single(c => c.Name == "tags");
        Assert.Null(tags.PortableType);
    }

    [Fact]
    public async Task Keys_AreStructured_WithNamesAndReferentialActions()
    {
        var snapshot = await ReadAsync("sales");
        var customers = snapshot.Tables.Single(t => t.Name == "customers");
        var orders = snapshot.Tables.Single(t => t.Name == "orders");

        Assert.Equal(["id"], customers.PrimaryKey!.Columns);
        Assert.Equal(["email"], Assert.Single(customers.UniqueKeys).Columns);
        Assert.Equal(["id", "line"], orders.PrimaryKey!.Columns);
        var fk = Assert.Single(orders.ForeignKeys);
        Assert.Equal("fk_orders_customer", fk.Name);
        Assert.Equal(["customer_id"], fk.Columns);
        Assert.Equal(("sales", "customers"), (fk.ReferencedSchema, fk.ReferencedTable));
        Assert.Equal(["id"], fk.ReferencedColumns);
        Assert.Equal(("CASCADE", "RESTRICT"), (fk.OnDelete, fk.OnUpdate));
        var check = Assert.Single(customers.Checks);
        Assert.Equal("ck_score", check.Name);
        Assert.Contains("score", check.Expression, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Indexes_ExcludeThoseBackingAKey_AndWarnAboutExpressionsAndPredicates()
    {
        var snapshot = await ReadAsync("sales");
        var orders = snapshot.Tables.Single(t => t.Name == "orders");

        Assert.Contains(orders.Indexes, i => i.Name == "ix_orders_customer" && i.Columns.SequenceEqual(["customer_id", "line"]) && !i.IsUnique);
        Assert.Contains(orders.Indexes, i => i.Name == "ux_orders_ref" && i.IsUnique);
        Assert.DoesNotContain(orders.Indexes, i => i.Name.EndsWith("_pkey", StringComparison.Ordinal));
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.partial_index" && w.Target == "sales.orders.ux_orders_ref");
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.index_expression" && w.Target == "sales.orders.ix_orders_expr");
        Assert.DoesNotContain(orders.Indexes, i => i.Name == "ix_orders_expr");
        Assert.Empty(snapshot.Tables.Single(t => t.Name == "customers").Indexes);
    }

    [Fact]
    public async Task RoundTrip_ModelToDdlToEmptyDatabaseToModel_IsTheSameModel()
    {
        var original = await ReadAsync("sales");
        await using var target = new PostgreSqlServer();
        await target.InitializeAsync();
        await target.SeedAsync("CREATE SCHEMA sales;");
        foreach (var statement in SchemaRoundTrip.Script(_connector, original))
        {
            await target.SeedAsync(statement);
        }

        await using var copy = (await _connector.ConnectionFactory.OpenAsync(target.Options(readOnly: true), Ct)).Value;
        var again = (await _connector.SchemaReader.ReadAsync(copy, "sales", Ct)).Value;

        Assert.Equal(SchemaRoundTrip.Canonical(original), SchemaRoundTrip.Canonical(again));

        SchemaRoundTrip.AssertNoDifferences(original, again);

        var desired = SchemaRoundTrip.Extend(original);
        foreach (var statement in SchemaRoundTrip.SyncScript(_connector, desired, again))
        {
            await target.SeedAsync(statement);
        }

        await using var synced = (await _connector.ConnectionFactory.OpenAsync(target.Options(readOnly: true), Ct)).Value;
        SchemaRoundTrip.AssertNoDifferences(desired, (await _connector.SchemaReader.ReadAsync(synced, "sales", Ct)).Value);
    }
}
