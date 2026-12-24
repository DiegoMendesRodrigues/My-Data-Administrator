using System.Data.Common;
using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.DuckDb;

/// <summary>DuckDB specifics beyond the contract suite (ADR-MDA-013), on temporary files.</summary>
public sealed class DuckDbConnectorTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-duckdb", Guid.NewGuid().ToString("N"));
    private readonly List<IDatabaseSession> _sessions = [];
    private readonly DuckDbConnector _connector = new(TimeProvider.System);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => Path.Combine(_directory, "shop.duckdb");

    private string FilesDirectory => Path.Combine(_directory, "files").Replace('\\', '/');

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(FilesDirectory);
        File.WriteAllText(Path.Combine(FilesDirectory, "sales.csv"), "region,amount\nnorth,10\nsouth,25\nnorth,5\n");
        File.WriteAllText(Path.Combine(FilesDirectory, "events.json"), """[{"kind":"click","n":3},{"kind":"view","n":7}]""");
        using var connection = new DuckDBConnection($"Data Source={DatabasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            CREATE SCHEMA sales;
            CREATE SEQUENCE sales.customer_ids START 100;
            CREATE TABLE sales.customers (
                id INTEGER PRIMARY KEY DEFAULT nextval('sales.customer_ids'),
                email VARCHAR NOT NULL UNIQUE,
                score DECIMAL(10,2) CHECK (score >= 0),
                tags VARCHAR[]);
            CREATE INDEX ix_customers_score ON sales.customers (score);
            CREATE VIEW sales.v_customers AS SELECT email FROM sales.customers;
            CREATE MACRO sales.add_tax(x) AS x * 1.1;
            CREATE MACRO sales.top_n(n) AS TABLE SELECT * FROM sales.customers ORDER BY score DESC LIMIT n;
            INSERT INTO sales.customers (email, score, tags) VALUES ('ana@x', 9.5, ['a', NULL]), ('bia@x', 7, []);
            COPY (SELECT * FROM range(5) t(n)) TO '{FilesDirectory}/numbers.parquet' (FORMAT parquet);
            """;
        command.ExecuteNonQuery();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void ConnectionString_DisablesExtensionDownloadsAndQuotesThePath()
    {
        var factory = new DuckDbConnectionFactory(new DuckDbProvider(), TimeProvider.System);
        var odd = Path.Combine(_directory, "a;b=c.duckdb");
        File.Copy(DatabasePath, odd);

        var builder = new DbConnectionStringBuilder { ConnectionString = factory.BuildConnectionString(Options(odd, readOnly: true)).Value };

        Assert.Equal(Path.GetFullPath(odd), builder["Data Source"]);
        Assert.Equal("false", builder["autoinstall_known_extensions"]);
        Assert.Equal("false", builder["allow_community_extensions"]);
        Assert.Equal("READ_ONLY", builder["ACCESS_MODE"]);
    }

    [Fact]
    public async Task MissingFile_IsNotFoundAndNeverCreated()
    {
        var missing = Path.Combine(_directory, "missing.duckdb");

        var result = await _connector.ConnectionFactory.TestAsync(Options(missing), Ct);

        Assert.Equal(("duckdb.file_not_found", ErrorCategory.NotFound), (result.Error!.Code, result.Error.Category));
        Assert.False(File.Exists(missing));
    }

    [Fact]
    public async Task InMemory_ReadOnlyIsRejectedAndReadWriteWorks()
    {
        var rejected = await _connector.ConnectionFactory.OpenAsync(Options(":memory:", readOnly: true), Ct);
        Assert.Equal("duckdb.read_only_memory", rejected.Error!.Code);

        var session = await OpenAsync(":memory:");
        Assert.Equal("memory", session.Descriptor.ServerIdentity);
        Assert.StartsWith("v", session.Descriptor.ServerVersion, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_CsvParquetAndJsonAreQueryable()
    {
        var session = await OpenAsync(":memory:");

        var csv = await RowsAsync(session, $"SELECT region, sum(amount) FROM read_csv('{FilesDirectory}/sales.csv') GROUP BY region ORDER BY region");
        Assert.Equal([["north", "15"], ["south", "25"]], csv.Select(r => r.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()));

        var parquet = await RowsAsync(session, $"SELECT sum(n) FROM '{FilesDirectory}/numbers.parquet'");
        Assert.Equal(10L, Convert.ToInt64(parquet.Single()[0], System.Globalization.CultureInfo.InvariantCulture));

        var json = await RowsAsync(session, $"SELECT kind FROM read_json('{FilesDirectory}/events.json') WHERE n > 5");
        Assert.Equal("view", json.Single()[0]);
    }

    [Fact]
    public async Task ReadOnly_RejectsWritesButReadsFiles()
    {
        var session = await OpenAsync(DatabasePath, readOnly: true);

        var update = await ExecuteAsync(session, "UPDATE sales.customers SET score = 0");
        Assert.Equal((ErrorCategory.Authorization, "duckdb.read_only"), (update.Error!.Category, update.Error.Code));
        Assert.Single(await RowsAsync(session, $"SELECT count(*) FROM read_csv('{FilesDirectory}/sales.csv')"));
    }

    [Fact]
    public async Task Metadata_ListsDatabasesSchemasAndObjects()
    {
        var session = await OpenAsync(DatabasePath, readOnly: true);

        var databases = await ChildrenAsync(session, null);
        var shop = Assert.Single(databases);
        Assert.Equal(("shop", DatabaseObjectKind.Catalog), (shop.Name, shop.Kind));
        Assert.Equal(["main", "sales"], (await ChildrenAsync(session, shop.Id)).Select(s => s.Name));

        var objects = await ChildrenAsync(session, "schema/shop/sales");
        Assert.Equal(
            [("customers", DatabaseObjectKind.Table), ("v_customers", DatabaseObjectKind.View), ("customer_ids", DatabaseObjectKind.Sequence),
             ("add_tax", DatabaseObjectKind.Function), ("top_n", DatabaseObjectKind.Function)],
            objects.Select(o => (o.Name, o.Kind)));

        var children = await ChildrenAsync(session, "table/shop/sales/customers");
        var id = children.Single(c => c.Name == "id");
        Assert.Equal((true, false, "INTEGER"), (id.IsPrimaryKey, id.IsNullable, id.DataType));
        Assert.Equal("VARCHAR[]", children.Single(c => c.Name == "tags").DataType);
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Index && c.Name == "ix_customers_score");
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Constraint && c.Name == "customers_email_key");
        Assert.DoesNotContain(children, c => c.Kind == DatabaseObjectKind.Constraint && c.Name.EndsWith("_not_null", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreateScripts_RebuildTheObjectsInAnotherDatabase()
    {
        var source = await OpenAsync(DatabasePath, readOnly: true);
        var metadata = _connector.MetadataProvider;
        string[] ids =
        [
            "schema/shop/sales", "sequence/shop/sales/customer_ids", "table/shop/sales/customers",
            "index/shop/sales/customers/ix_customers_score", "view/shop/sales/v_customers",
            "function/shop/sales/add_tax", "function/shop/sales/top_n",
        ];
        var scripts = new List<string>();
        foreach (var objectId in ids)
        {
            var script = await metadata.GetCreateScriptAsync(source, objectId, Ct);
            Assert.True(script.IsSuccess, $"{objectId}: {script.Error}");
            scripts.Add(script.Value);
        }

        Assert.Contains("ATTACH", (await metadata.GetCreateScriptAsync(source, "catalog/shop", Ct)).Value, StringComparison.Ordinal);
        Assert.True((await metadata.GetCreateScriptAsync(source, "constraint/shop/sales/customers/customers_email_key", Ct)).IsUnsupported);
        Assert.Equal(ErrorCategory.NotFound, (await metadata.GetCreateScriptAsync(source, "table/shop/sales/nope", Ct)).Error!.Category);

        var target = await OpenAsync(":memory:");
        foreach (var script in scripts)
        {
            var created = await ExecuteAsync(target, script);
            Assert.True(created.IsSuccess, $"{script}: {created.Error}");
        }

        Assert.Empty(await RowsAsync(target, "SELECT * FROM sales.v_customers"));
        Assert.Single(await RowsAsync(target, "SELECT index_name FROM duckdb_indexes() WHERE schema_name = 'sales'"));
        Assert.Equal(11m, Convert.ToDecimal((await RowsAsync(target, "SELECT sales.add_tax(10)")).Single()[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Backup_ExportsTheDatabase_AndRestoreImportsItIntoAnEmptyOne()
    {
        var backup = _connector.Backup!;
        var folder = Path.Combine(_directory, "export").Replace('\\', '/');
        var source = await OpenAsync(DatabasePath);

        var export = backup.BuildBackup(null, folder).Value;
        Assert.True((await ExecuteAsync(source, export.Main.Text)).IsSuccess);

        var target = await OpenAsync(":memory:");
        var import = backup.BuildRestore(null, folder).Value;
        var restored = await ExecuteAsync(target, import.Main.Text);
        Assert.True(restored.IsSuccess, restored.Error?.ToString());
        Assert.Equal(2L, Convert.ToInt64((await RowsAsync(target, "SELECT count(*) FROM sales.customers")).Single()[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Values_NestedTypesAreReadableText()
    {
        var session = await OpenAsync(":memory:");

        var row = (await RowsAsync(session, "SELECT [1, NULL, 3], ['a', NULL], {'x': 5, 'y': 'b'}, MAP {'k': [1, 2]}, 1.5::DECIMAL(4,2), NULL::INTEGER[]")).Single();

        Assert.Equal("[1, NULL, 3]", row[0]);
        Assert.Equal("[a, NULL]", row[1]);
        Assert.Equal("{x: 5, y: b}", row[2]);
        Assert.Equal("{k: [1, 2]}", row[3]);
        Assert.Equal(1.5m, row[4]);
        Assert.Null(row[5]);
    }

    [Fact]
    public async Task Transactions_UseSnapshotIsolationAndRollBack()
    {
        var session = await OpenAsync(DatabasePath);

        Assert.True((await session.BeginTransactionAsync(new TransactionOptions("READ COMMITTED", false), Ct)).IsFailure);
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions("SNAPSHOT", false), Ct)).IsSuccess);
        Assert.True((await ExecuteAsync(session, "DELETE FROM sales.customers")).IsSuccess);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
        Assert.Equal(2L, Convert.ToInt64((await RowsAsync(session, "SELECT count(*) FROM sales.customers")).Single()[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Errors_AreMappedFromTheMessageClass()
    {
        var session = await OpenAsync(DatabasePath);

        Assert.Equal(("duckdb.parser", ErrorCategory.Syntax), Describe(await ExecuteAsync(session, "SELEC 1")));
        Assert.Equal(("duckdb.catalog", ErrorCategory.NotFound), Describe(await ExecuteAsync(session, "SELECT * FROM nope")));
        Assert.Equal(("duckdb.constraint", ErrorCategory.Constraint), Describe(await ExecuteAsync(session, "INSERT INTO sales.customers (email) VALUES ('ana@x')")));
        Assert.Equal(("duckdb.conversion", ErrorCategory.Conversion), Describe(await ExecuteAsync(session, "SELECT 'abc'::INTEGER")));
        Assert.Equal(("duckdb.binder", ErrorCategory.Syntax), Describe(await ExecuteAsync(session, "SELECT missing_column FROM sales.customers")));

        static (string, ErrorCategory) Describe<T>(Result<T> result) => (result.Error!.Code, result.Error.Category);
    }

    [Fact]
    public async Task Cancel_InterruptsTheQueryAndTheSessionStaysUsable()
    {
        var session = await OpenAsync(":memory:");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(300));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();

        var result = await _connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("SELECT count(*) FROM range(100000000000)", new Dictionary<string, object?>(), 60, false), null, cts.Token);

        Assert.True(result.IsCancelled);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10));
        Assert.Single(await RowsAsync(session, "SELECT 42"));
    }

    [Fact]
    public async Task LargeResult_IsTruncatedAndParametersBind()
    {
        var session = await OpenAsync(":memory:");

        var truncated = await RowsAsync(session, "SELECT * FROM range(50000)");
        Assert.Equal(AdoNetProvider.MaxBufferedRowsPerSet, truncated.Count);

        var bound = await _connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("SELECT $n + 1", new Dictionary<string, object?> { ["@n"] = 41 }, 30, false), null, Ct);
        Assert.Equal(42, Convert.ToInt32((await ReadAsync(bound.Value.ResultSets.Single())).Single()[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static ConnectionOptions Options(string endpoint, bool readOnly = false) =>
        new(endpoint, null, null, null, readOnly, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    private string CreateSchemaDatabase()
    {
        var path = Path.Combine(_directory, "schema.duckdb");
        using (var connection = new DuckDBConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE customers (
                    id INTEGER PRIMARY KEY,
                    email VARCHAR NOT NULL UNIQUE,
                    score DECIMAL(10,2) DEFAULT 0 CHECK (score >= 0),
                    tags VARCHAR[]);
                CREATE TABLE orders (
                    id INTEGER,
                    line INTEGER,
                    customer_id INTEGER REFERENCES customers (id),
                    PRIMARY KEY (id, line));
                CREATE INDEX ix_customers_score ON customers (score);
                CREATE UNIQUE INDEX ux_orders_customer ON orders (customer_id, line);
                CREATE VIEW v_customers AS SELECT email FROM customers;
                """;
            command.ExecuteNonQuery();
        }

        return path;
    }

    [Fact]
    public async Task RoundTrip_ModelToDdlToEmptyDatabaseToModel_IsTheSameModel()
    {
        var original = (await _connector.SchemaReader.ReadAsync(await OpenAsync(CreateSchemaDatabase(), readOnly: true), null, Ct)).Value;
        var copyPath = Path.Combine(_directory, "copy.duckdb");
        using (var connection = new DuckDBConnection($"Data Source={copyPath}"))
        {
            connection.Open();
            foreach (var statement in SchemaRoundTrip.Script(_connector, original))
            {
                using var command = connection.CreateCommand();
                command.CommandText = statement;
                command.ExecuteNonQuery();
            }
        }

        var againSession = await OpenAsync(copyPath, readOnly: true);
        var again = (await _connector.SchemaReader.ReadAsync(againSession, null, Ct)).Value;
        await againSession.DisposeAsync();

        Assert.Equal(SchemaRoundTrip.Canonical(original), SchemaRoundTrip.Canonical(again));

        SchemaRoundTrip.AssertNoDifferences(original, again);

        var desired = SchemaRoundTrip.Extend(original);
        using (var connection = new DuckDBConnection($"Data Source={copyPath}"))
        {
            connection.Open();
            foreach (var statement in SchemaRoundTrip.SyncScript(_connector, desired, again))
            {
                using var command = connection.CreateCommand();
                command.CommandText = statement;
                command.ExecuteNonQuery();
            }
        }

        var synced = (await _connector.SchemaReader.ReadAsync(await OpenAsync(copyPath, readOnly: true), null, Ct)).Value;
        SchemaRoundTrip.AssertNoDifferences(desired, synced);
    }

    [Fact]
    public async Task SchemaReader_ReadsKeysChecksAndIndexes()
    {
        var session = await OpenAsync(CreateSchemaDatabase(), readOnly: true);
        var snapshot = (await _connector.SchemaReader.ReadAsync(session, null, Ct)).Value;

        Assert.Equal("duckdb", snapshot.Dialect);
        Assert.Equal(["customers", "orders"], snapshot.Tables.Select(t => t.Name));
        var customers = snapshot.Tables[0];
        Assert.Equal("main", customers.Schema);
        Assert.Equal(["id", "email", "score", "tags"], customers.Columns.Select(c => c.Name));
        Assert.Equal((AdminColumnType.Integer, false), (customers.Columns[0].PortableType, customers.Columns[0].IsNullable));
        Assert.Equal(("DECIMAL(10,2)", 10, 2, "0"), (customers.Columns[2].NativeType, customers.Columns[2].Precision, customers.Columns[2].Scale, customers.Columns[2].DefaultValue));
        Assert.Null(customers.Columns[3].PortableType);
        Assert.Equal(["id"], customers.PrimaryKey!.Columns);
        Assert.Equal(["email"], Assert.Single(customers.UniqueKeys).Columns);
        Assert.Contains("score", Assert.Single(customers.Checks).Expression, StringComparison.Ordinal);
        Assert.Equal(("ix_customers_score", false), (customers.Indexes[0].Name, customers.Indexes[0].IsUnique));
        var orders = snapshot.Tables[1];
        Assert.Equal(["id", "line"], orders.PrimaryKey!.Columns);
        var fk = Assert.Single(orders.ForeignKeys);
        Assert.Equal("customers", fk.ReferencedTable);
        Assert.Equal(["customer_id"], fk.Columns);
        Assert.Equal(["id"], fk.ReferencedColumns);
        var unique = Assert.Single(orders.Indexes);
        Assert.Equal(["customer_id", "line"], unique.Columns);
        Assert.True(unique.IsUnique);
    }

    [Theory]
    [InlineData("CREATE INDEX ix ON t(a)", new[] { "a" })]
    [InlineData("CREATE UNIQUE INDEX ix ON main.t(a, \"B c\")", new[] { "a", "B c" })]
    [InlineData("CREATE INDEX ix ON t(lower(a))", new string[0])]
    [InlineData(null, new string[0])]
    public void IndexColumns_ReadsOnlyAPlainColumnList(string? sql, string[] expected) =>
        Assert.Equal(expected, DuckDbSchemaReader.IndexColumns(sql));

    [Fact]
    public async Task Plans_AreReadAsATree()
    {
        var session = await OpenAsync(DatabasePath);

        var plan = await PlanProbe.ExplainAsync(_connector, session, "SELECT * FROM sales.customers c JOIN sales.customers d ON d.id = c.id", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ObjectName?.Contains("customers", StringComparison.Ordinal) == true && n.EstimatedRows is not null);
    }

    // The statement really runs, and the steps say how many rows came out (ADR-MDA-068).
    [Fact]
    public async Task Measured_PlanCarriesWhatEachStepReallyDid()
    {
        var session = await OpenAsync(DatabasePath);

        var plan = await PlanProbe.MeasureAsync(_connector, session, "SELECT * FROM sales.customers c JOIN sales.customers d ON d.id = c.id", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ActualRows is > 0);
    }

    private async Task<IDatabaseSession> OpenAsync(string endpoint, bool readOnly = false)
    {
        var opened = await _connector.ConnectionFactory.OpenAsync(Options(endpoint, readOnly), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.ToString());
        _sessions.Add(opened.Value);
        return opened.Value;
    }

    private async Task<IReadOnlyList<DatabaseObject>> ChildrenAsync(IDatabaseSession session, string? parent) =>
        (await _connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(parent, null, null, 1000, null), Ct)).Value;

    private Task<Result<QueryExecutionResult>> ExecuteAsync(IDatabaseSession session, string sql) =>
        _connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);

    private async Task<List<IReadOnlyList<object?>>> RowsAsync(IDatabaseSession session, string sql)
    {
        var result = await ExecuteAsync(session, sql);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        return await ReadAsync(result.Value.ResultSets.Single());
    }

    private static async Task<List<IReadOnlyList<object?>>> ReadAsync(QueryResultSet set)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }
}
