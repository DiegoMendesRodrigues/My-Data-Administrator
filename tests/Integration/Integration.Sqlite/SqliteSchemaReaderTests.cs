using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Sqlite;

/// <summary>Reverse engineering of a SQLite file (RF-MDA-040, ADR-MDA-025).</summary>
public sealed class SqliteSchemaReaderTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-sqlite-schema", Guid.NewGuid().ToString("N"));
    private readonly SqliteConnector _connector = new(TimeProvider.System);
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => Path.Combine(_directory, "shop.db");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        await using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE customers (
                    id INTEGER PRIMARY KEY,
                    email TEXT NOT NULL UNIQUE,
                    city VARCHAR(80) DEFAULT 'Recife',
                    score NUMERIC(10,2) CHECK (score >= 0));
                CREATE TABLE orders (
                    id INTEGER NOT NULL,
                    line INTEGER NOT NULL,
                    customer_id INTEGER NOT NULL REFERENCES customers(id) ON DELETE CASCADE ON UPDATE SET NULL,
                    ref_email TEXT,
                    PRIMARY KEY (id, line));
                CREATE INDEX ix_orders_customer ON orders (customer_id, line DESC);
                CREATE UNIQUE INDEX ux_orders_ref ON orders (ref_email);
                CREATE INDEX ix_orders_expr ON orders (lower(ref_email));
                CREATE TABLE child (pid INTEGER REFERENCES customers);
                CREATE VIEW v_customers AS SELECT email FROM customers;
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        var options = new ConnectionOptions(DatabasePath, null, null, null, true, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        _session = (await _connector.ConnectionFactory.OpenAsync(options, Ct)).Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    private async Task<SchemaSnapshot> ReadAsync(string? schema = null)
    {
        var result = await _connector.SchemaReader.ReadAsync(_session!, schema, Ct);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        return result.Value;
    }

    [Fact]
    public async Task RoundTrip_ModelToDdlToEmptyDatabaseToModel_IsTheSameModel()
    {
        var original = await ReadAsync();
        var copyPath = Path.Combine(_directory, "copy.db");
        await using (var connection = new SqliteConnection($"Data Source={copyPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            foreach (var statement in SchemaRoundTrip.Script(_connector, original))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(Ct);
            }
        }

        var options = new ConnectionOptions(copyPath, null, null, null, true, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        await using var copy = (await _connector.ConnectionFactory.OpenAsync(options, Ct)).Value;
        var again = (await _connector.SchemaReader.ReadAsync(copy, null, Ct)).Value;

        Assert.Equal(SchemaRoundTrip.Canonical(original), SchemaRoundTrip.Canonical(again));

        SchemaRoundTrip.AssertNoDifferences(original, again);

        // Synchronization: the copy is taken to a structure with a new table, column and index, and then reads back as that structure.
        var desired = SchemaRoundTrip.Extend(original);
        await using (var connection = new SqliteConnection($"Data Source={copyPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            foreach (var statement in SchemaRoundTrip.SyncScript(_connector, desired, again))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(Ct);
            }
        }

        await using var synced = (await _connector.ConnectionFactory.OpenAsync(options, Ct)).Value;
        SchemaRoundTrip.AssertNoDifferences(desired, (await _connector.SchemaReader.ReadAsync(synced, null, Ct)).Value);
    }

    [Fact]
    public async Task ReadsTablesInOrder_WithoutViews_AndTheFileNameOnly()
    {
        var snapshot = await ReadAsync();

        Assert.Equal("sqlite", snapshot.Dialect);
        Assert.Equal("shop.db", snapshot.DatabaseName);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.ServerVersion));
        Assert.Equal(["child", "customers", "orders"], snapshot.Tables.Select(t => t.Name));
        Assert.All(snapshot.Tables, t => Assert.Equal("main", t.Schema));
    }

    [Fact]
    public async Task Columns_CarryTypesDefaultsNullabilityAndTheRowIdAlias()
    {
        var customers = (await ReadAsync()).Tables.Single(t => t.Name == "customers");

        Assert.Equal(["id", "email", "city", "score"], customers.Columns.Select(c => c.Name));
        var id = customers.Columns[0];
        Assert.True(id.IsIdentity);
        Assert.False(id.IsNullable);
        Assert.Equal(AdminColumnType.Integer, id.PortableType);
        Assert.False(customers.Columns[1].IsNullable);
        var city = customers.Columns[2];
        Assert.Equal("VARCHAR(80)", city.NativeType);
        Assert.Equal(AdminColumnType.Text, city.PortableType);
        Assert.Equal(80, city.Length);
        Assert.Equal("'Recife'", city.DefaultValue);
        Assert.True(city.IsNullable);
        var score = customers.Columns[3];
        Assert.Equal(AdminColumnType.Decimal, score.PortableType);
        Assert.Equal((10, 2), (score.Precision, score.Scale));
    }

    [Fact]
    public async Task Keys_PrimaryUniqueAndForeign_AreStructured()
    {
        var snapshot = await ReadAsync();
        var customers = snapshot.Tables.Single(t => t.Name == "customers");
        var orders = snapshot.Tables.Single(t => t.Name == "orders");

        Assert.Equal(["id"], customers.PrimaryKey!.Columns);
        Assert.Equal(["email"], Assert.Single(customers.UniqueKeys).Columns);
        Assert.Equal(["id", "line"], orders.PrimaryKey!.Columns);
        Assert.False(orders.Columns[0].IsIdentity);
        var fk = Assert.Single(orders.ForeignKeys);
        Assert.Equal(["customer_id"], fk.Columns);
        Assert.Equal("customers", fk.ReferencedTable);
        Assert.Equal(["id"], fk.ReferencedColumns);
        Assert.Equal("CASCADE", fk.OnDelete);
        Assert.Equal("SET NULL", fk.OnUpdate);
    }

    [Fact]
    public async Task AForeignKeyWithoutATarget_ResolvesToThePrimaryKeyOfTheReferencedTable()
    {
        var child = (await ReadAsync()).Tables.Single(t => t.Name == "child");

        var fk = Assert.Single(child.ForeignKeys);
        Assert.Equal(["pid"], fk.Columns);
        Assert.Equal(["id"], fk.ReferencedColumns);
        Assert.Equal("NO ACTION", fk.OnDelete);
    }

    [Fact]
    public async Task Indexes_KeepOrderAndUniqueness_AndExpressionsAreWarnedAbout()
    {
        var snapshot = await ReadAsync();
        var orders = snapshot.Tables.Single(t => t.Name == "orders");

        Assert.Contains(orders.Indexes, i => i.Name == "ix_orders_customer" && i.Columns.SequenceEqual(["customer_id", "line"]) && !i.IsUnique);
        Assert.Contains(orders.Indexes, i => i.Name == "ux_orders_ref" && i.IsUnique);
        Assert.DoesNotContain(orders.Indexes, i => i.Name == "ix_orders_expr");
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.index_expression" && w.Target == "main.orders.ix_orders_expr");
    }

    [Fact]
    public async Task CheckConstraints_AreNotRead_AndTheSnapshotSaysSo()
    {
        var snapshot = await ReadAsync();

        Assert.All(snapshot.Tables, t => Assert.Empty(t.Checks));
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.checks_not_read" && w.Target == "main.customers");
    }

    [Fact]
    public async Task ASchemaFilter_LimitsTheRead()
    {
        Assert.Empty((await ReadAsync("other")).Tables);
        Assert.Equal(3, (await ReadAsync("main")).Tables.Count);
    }
}
