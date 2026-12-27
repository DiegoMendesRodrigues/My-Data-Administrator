using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.SqlServer;

/// <summary>SQL Server specifics beyond the contract suite, against a disposable database.</summary>
public sealed class SqlServerConnectorTests : IAsyncLifetime
{
    private readonly SqlServerServer _server = new();
    private readonly SqlServerConnector _connector = new(TimeProvider.System);
    private readonly List<IDatabaseSession> _sessions = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _server.InitializeAsync();
        await _server.SeedAsync("""
            CREATE SCHEMA sales;
            GO
            CREATE TABLE sales.regions (code char(2) NOT NULL CONSTRAINT pk_regions PRIMARY KEY);
            CREATE TABLE sales.customers (
                id bigint IDENTITY(10,5) NOT NULL CONSTRAINT pk_customers PRIMARY KEY,
                email nvarchar(200) NOT NULL CONSTRAINT uq_customers_email UNIQUE,
                region char(2) NULL CONSTRAINT fk_customers_region REFERENCES sales.regions (code) ON DELETE SET NULL,
                score decimal(10,2) NULL CONSTRAINT ck_customers_score CHECK (score >= 0),
                city nvarchar(80) NULL CONSTRAINT df_customers_city DEFAULT (N'Recife'),
                email_upper AS UPPER(email));
            CREATE INDEX ix_customers_city ON sales.customers (city DESC) INCLUDE (score) WHERE city IS NOT NULL;
            CREATE SEQUENCE sales.invoice_no AS int START WITH 1000 INCREMENT BY 5;
            INSERT INTO sales.regions VALUES ('PE');
            INSERT INTO sales.customers (email, region, score) VALUES (N'ana@x', 'PE', 9.5), (N'bia@x', NULL, 7);
            GO
            CREATE VIEW sales.v_customers AS SELECT email FROM sales.customers;
            GO
            CREATE PROCEDURE sales.touch AS SELECT 1;
            GO
            CREATE FUNCTION sales.add_one (@a int) RETURNS int AS BEGIN RETURN @a + 1; END;
            GO
            CREATE TRIGGER sales.trg_customers ON sales.customers AFTER UPDATE AS SET NOCOUNT ON;
            """);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        await _server.DisposeAsync();
    }

    // Only the server knows: the semicolon is optional, procedures open transactions and COMMIT may be nested.
    [Fact]
    public async Task TypedTransactions_AreAskedToTheServer()
    {
        var session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(), Ct)).Value!;
        _sessions.Add(session);
        var options = new TransactionOptions(null, false);

        Assert.True((await ExecuteAsync(session, "SELECT 1 BEGIN TRAN BEGIN TRAN")).IsSuccess);
        Assert.Equal("sqlserver.transaction_open", (await session.BeginTransactionAsync(options, Ct)).Error?.Code);
        Assert.True((await ExecuteAsync(session, "COMMIT")).IsSuccess);
        Assert.Equal("sqlserver.transaction_open", (await session.BeginTransactionAsync(options, Ct)).Error?.Code);
        Assert.True((await ExecuteAsync(session, "COMMIT")).IsSuccess);
        Assert.True((await session.BeginTransactionAsync(options, Ct)).IsSuccess);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
    }

    [Fact]
    public async Task Test_ReportsDatabaseAndVersion()
    {
        var info = (await _connector.ConnectionFactory.TestAsync(_server.Options(), Ct)).Value;

        Assert.StartsWith(_server.Database + "@", info.ServerIdentity, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(info.ServerVersion));
    }

    [Fact]
    public async Task WrongPassword_IsAuthenticationErrorWithoutThePassword()
    {
        Assert.SkipWhen(_server.Admin.IntegratedSecurity, "The test server uses integrated authentication (LocalDB).");
        var result = await _connector.ConnectionFactory.TestAsync(_server.Options(password: "Wrong-Pass-91c2"), Ct);

        Assert.Equal(ErrorCategory.Authentication, result.Error!.Category);
        Assert.DoesNotContain("Wrong-Pass-91c2", result.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Metadata_ListsEveryObjectKind()
    {
        var session = await OpenAsync();

        var schemas = await ChildrenAsync(session, null);
        Assert.Contains("dbo", schemas.Select(s => s.Name));
        Assert.Contains("sales", schemas.Select(s => s.Name));
        Assert.DoesNotContain("sys", schemas.Select(s => s.Name));
        Assert.DoesNotContain("db_owner", schemas.Select(s => s.Name));

        var objects = await ChildrenAsync(session, "schema/sales");
        Assert.Equal(DatabaseObjectKind.Table, objects.Single(o => o.Name == "customers").Kind);
        Assert.Equal(DatabaseObjectKind.View, objects.Single(o => o.Name == "v_customers").Kind);
        Assert.Equal(DatabaseObjectKind.Procedure, objects.Single(o => o.Name == "touch").Kind);
        Assert.Equal(DatabaseObjectKind.Function, objects.Single(o => o.Name == "add_one").Kind);
        Assert.Equal(DatabaseObjectKind.Sequence, objects.Single(o => o.Name == "invoice_no").Kind);

        var children = await ChildrenAsync(session, "table/sales/customers");
        Assert.Equal((true, false, "bigint"), (children.Single(c => c.Name == "id").IsPrimaryKey, children.Single(c => c.Name == "id").IsNullable, children.Single(c => c.Name == "id").DataType));
        Assert.Equal("nvarchar(200)", children.Single(c => c.Name == "email").DataType);
        Assert.Equal("decimal(10,2)", children.Single(c => c.Name == "score").DataType);
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Index && c.Name == "ix_customers_city");
        Assert.Equal(
            ["ck_customers_score", "df_customers_city", "fk_customers_region", "pk_customers", "uq_customers_email"],
            children.Where(c => c.Kind == DatabaseObjectKind.Constraint).Select(c => c.Name).Order());
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Trigger && c.Name == "trg_customers");
    }

    [Fact]
    public async Task CreateScripts_RebuildTheObjects()
    {
        var session = await OpenAsync();
        var metadata = _connector.MetadataProvider;

        var table = (await metadata.GetCreateScriptAsync(session, "table/sales/customers", Ct)).Value;
        Assert.Contains("[id] bigint IDENTITY(10,5) NOT NULL", table, StringComparison.Ordinal);
        Assert.Contains("CONSTRAINT [pk_customers] PRIMARY KEY CLUSTERED ([id])", table, StringComparison.Ordinal);
        Assert.Contains("REFERENCES [sales].[regions] ([code]) ON DELETE SET NULL", table, StringComparison.Ordinal);
        Assert.Contains("[email_upper] AS (upper([email]))", table, StringComparison.Ordinal);
        Assert.Contains("INCLUDE ([score]) WHERE ([city] IS NOT NULL)", table, StringComparison.Ordinal);

        // The rebuilt script runs in another schema.
        var copy = table.Replace("[sales].[customers]", "[copy].[customers]", StringComparison.Ordinal);
        foreach (var name in new[] { "pk_customers", "uq_customers_email", "fk_customers_region", "ck_customers_score", "df_customers_city" })
        {
            copy = copy.Replace($"[{name}]", $"[{name}_copy]", StringComparison.Ordinal);
        }

        Assert.True((await ExecuteAsync(session, "EXEC('CREATE SCHEMA copy');")).IsSuccess);
        var created = await ExecuteAsync(session, copy);
        Assert.True(created.IsSuccess, created.Error?.Message + "\n" + copy);

        Assert.StartsWith("CREATE VIEW", (await metadata.GetCreateScriptAsync(session, "view/sales/v_customers", Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE PROCEDURE", (await metadata.GetCreateScriptAsync(session, "procedure/sales/touch", Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE TRIGGER", (await metadata.GetCreateScriptAsync(session, "trigger/sales/customers/trg_customers", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("INCREMENT BY 5", (await metadata.GetCreateScriptAsync(session, "sequence/sales/invoice_no", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("DEFAULT (N'Recife') FOR [city]", (await metadata.GetCreateScriptAsync(session, "constraint/sales/customers/df_customers_city", Ct)).Value, StringComparison.Ordinal);
        Assert.True((await metadata.GetCreateScriptAsync(session, "column/sales/customers/id", Ct)).IsUnsupported);
        Assert.Equal(ErrorCategory.NotFound, (await metadata.GetCreateScriptAsync(session, "table/sales/nope", Ct)).Error!.Category);
    }

    [Fact]
    public async Task ReadOnly_RejectsAndRollsBackWritesButAllowsReads()
    {
        var session = await OpenAsync(readOnly: true);

        var select = await ExecuteAsync(session, "SELECT COUNT(*) FROM sales.customers");
        Assert.True(select.IsSuccess, select.Error?.ToString());
        var update = await ExecuteAsync(session, "UPDATE sales.customers SET score = 0");
        Assert.Equal("sqlserver.read_only", update.Error!.Code);
        var ddl = await ExecuteAsync(session, "CREATE TABLE sales.sneaky (id int)");
        Assert.Equal("sqlserver.read_only", ddl.Error!.Code);
        var commit = await ExecuteAsync(session, "INSERT INTO sales.regions VALUES ('SP'); COMMIT;");
        Assert.Equal("sqlserver.read_only_transaction", commit.Error!.Code);

        var check = await OpenAsync();
        var rows = await ReadAsync((await ExecuteAsync(check, "SELECT MIN(score), OBJECT_ID('sales.sneaky') FROM sales.customers")).Value.ResultSets.Single());
        Assert.Equal(7m, rows.Single()[0]);
        Assert.Null(rows.Single()[1]);
    }

    [Fact]
    public async Task ReadOnly_DoesNotProtectSequences_WhichIsWhyTheClassifierBlocksThem()
    {
        // The rollback of the read-only mode does not give sequence numbers back (ADR-MDA-011).
        const string current = "SELECT CAST(current_value AS int) FROM sys.sequences WHERE object_id = OBJECT_ID('sales.invoice_no')";
        var check = await OpenAsync();
        var before = (int)(await ReadAsync((await ExecuteAsync(check, current)).Value.ResultSets.Single())).Single()[0]!;
        var session = await OpenAsync(readOnly: true);

        await ExecuteAsync(session, "SELECT NEXT VALUE FOR sales.invoice_no");
        await ExecuteAsync(session, "SELECT NEXT VALUE FOR sales.invoice_no");

        Assert.NotEqual(before, (int)(await ReadAsync((await ExecuteAsync(check, current)).Value.ResultSets.Single())).Single()[0]!);
    }

    [Fact]
    public async Task ReadOnly_InsideUserTransaction_UsesASavepoint()
    {
        var session = await OpenAsync(readOnly: true);
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions("SERIALIZABLE", false), Ct)).IsSuccess);

        Assert.Equal("sqlserver.read_only", (await ExecuteAsync(session, "DELETE FROM sales.customers")).Error!.Code);
        Assert.True((await ExecuteAsync(session, "SELECT COUNT(*) FROM sales.customers")).IsSuccess);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
    }

    [Fact]
    public async Task Values_OfCommonTypesAreReadable()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, """
            SELECT CAST('7d444840-9dc0-11d1-b245-5ffdce74fad2' AS uniqueidentifier), CAST(12.5 AS decimal(5,2)),
                   CAST('2026-12-19T10:00:00+00:00' AS datetimeoffset), 0x0102, CAST(N'olá' AS nvarchar(10)),
                   geography::Point(-8.05, -34.9, 4326), CAST(NULL AS int)
            """)).Value;

        var row = Assert.Single(await ReadAsync(result.ResultSets.Single()));
        Assert.Equal(Guid.Parse("7d444840-9dc0-11d1-b245-5ffdce74fad2"), row[0]);
        Assert.Equal(12.5m, row[1]);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero), row[2]);
        Assert.Equal(new byte[] { 1, 2 }, row[3]);
        Assert.Equal("olá", row[4]);
        Assert.Equal("SRID=4326;POINT(-34.9 -8.05)", Assert.IsType<SpatialValue>(row[5]).ToString());
        Assert.Null(row[6]);
    }

    [Fact]
    public async Task SpatialValues_KeepTheirShapeAndSystem()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, """
            SELECT geometry::STGeomFromText('POLYGON((0 0,4 0,4 4,0 4,0 0),(1 1,2 1,2 2,1 1))', 3857),
                   geometry::STGeomFromText('MULTIPOLYGON(((0 0,1 0,1 1,0 0)),((5 5,6 5,6 6,5 5)))', 0),
                   geometry::STGeomFromText('GEOMETRYCOLLECTION(POINT(1 1),LINESTRING(0 0,1 1),GEOMETRYCOLLECTION(POINT(2 2)))', 0),
                   geography::STGeomFromText('LINESTRING(-46.6 -23.5, -43.2 -22.9, -40 -20)', 4326),
                   geometry::STGeomFromText('POINT EMPTY', 0),
                   geometry::STGeomFromText('CIRCULARSTRING(0 0,1 1,2 0)', 0),
                   CAST(NULL AS geometry)
            """)).Value;

        var row = Assert.Single(await ReadAsync(result.ResultSets.Single()));
        Assert.Equal("SRID=3857;POLYGON((0 0,4 0,4 4,0 4,0 0),(1 1,2 1,2 2,1 1))", row[0]!.ToString());
        Assert.Equal("MULTIPOLYGON(((0 0,1 0,1 1,0 0)),((5 5,6 5,6 6,5 5)))", row[1]!.ToString());
        Assert.Equal("GEOMETRYCOLLECTION(POINT(1 1),LINESTRING(0 0,1 1),GEOMETRYCOLLECTION(POINT(2 2)))", row[2]!.ToString());
        Assert.Equal("SRID=4326;LINESTRING(-46.6 -23.5,-43.2 -22.9,-40 -20)", row[3]!.ToString());
        Assert.True(Assert.IsType<SpatialValue>(row[4]).Shape!.Geometry.IsEmpty);
        Assert.Equal("<geometry>", row[5]);
        Assert.Null(row[6]);
    }

    [Fact]
    public async Task Errors_AreMappedByNumber()
    {
        var session = await OpenAsync();

        Assert.Equal(ErrorCategory.Syntax, (await ExecuteAsync(session, "SELECT * FROM WHERE")).Error!.Category);
        Assert.Equal(ErrorCategory.Constraint, (await ExecuteAsync(session, "INSERT INTO sales.customers (email) VALUES (N'ana@x')")).Error!.Category);
        Assert.Equal(ErrorCategory.Conversion, (await ExecuteAsync(session, "SELECT 1/0")).Error!.Category);
        Assert.Equal(ErrorCategory.NotFound, (await _connector.ConnectionFactory.TestAsync(_server.Options() with { DatabaseOrCatalog = "mda_missing_db" }, Ct)).Error!.Category);
    }

    [Fact]
    public async Task LargeResult_IsTruncatedAndTheSessionStaysUsable()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, "SELECT a.object_id FROM sys.all_columns a CROSS JOIN sys.all_columns b")).Value;

        Assert.Equal(AdoNetProvider.MaxBufferedRowsPerSet, (await ReadAsync(result.ResultSets.Single())).Count);
        Assert.True((await ExecuteAsync(session, "SELECT 1")).IsSuccess);
    }

    [Fact]
    public async Task SchemaReader_ReadsTablesKeysIndexesAndChecks_AndWarnsAboutWhatItCannotRead()
    {
        var session = await OpenAsync(readOnly: true);

        var snapshot = (await _connector.SchemaReader.ReadAsync(session, null, Ct)).Value;

        Assert.Equal("sqlserver", snapshot.Dialect);
        Assert.Equal(["sales.customers", "sales.regions"], snapshot.Tables.Select(t => $"{t.Schema}.{t.Name}"));
        var customers = snapshot.Tables[0];
        Assert.Equal(["id", "email", "region", "score", "city", "email_upper"], customers.Columns.Select(c => c.Name));
        var id = customers.Columns[0];
        Assert.Equal(("bigint", AdminColumnType.BigInteger, false, true), (id.NativeType, id.PortableType, id.IsNullable, id.IsIdentity));
        var email = customers.Columns[1];
        Assert.Equal(("nvarchar(200)", AdminColumnType.Text, 200), (email.NativeType, email.PortableType, email.Length));
        Assert.Equal("decimal(10,2)", customers.Columns[3].NativeType);
        Assert.Equal((10, 2), (customers.Columns[3].Precision, customers.Columns[3].Scale));
        Assert.Equal("N'Recife'", customers.Columns[4].DefaultValue);
        Assert.Equal("pk_customers", customers.PrimaryKey!.Name);
        Assert.Equal(["id"], customers.PrimaryKey.Columns);
        Assert.Equal("uq_customers_email", Assert.Single(customers.UniqueKeys).Name);
        var fk = Assert.Single(customers.ForeignKeys);
        Assert.Equal(("fk_customers_region", "sales", "regions", "SET NULL", "NO ACTION"), (fk.Name, fk.ReferencedSchema, fk.ReferencedTable, fk.OnDelete, fk.OnUpdate));
        Assert.Equal(["region"], fk.Columns);
        Assert.Equal(["code"], fk.ReferencedColumns);
        var index = Assert.Single(customers.Indexes);
        Assert.Equal(("ix_customers_city", false), (index.Name, index.IsUnique));
        Assert.Equal("ck_customers_score", Assert.Single(customers.Checks).Name);
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.computed_column");
        Assert.Contains(snapshot.Warnings, w => w.Code == "schema.partial_index");
        Assert.Equal("char(2)", snapshot.Tables[1].Columns[0].NativeType);
    }

    [Fact]
    public async Task RoundTrip_ModelToDdlToEmptyDatabaseToModel_IsTheSameModel()
    {
        var original = (await _connector.SchemaReader.ReadAsync(await OpenAsync(readOnly: true), null, Ct)).Value;
        await using var target = new SqlServerServer();
        await target.InitializeAsync();
        await target.SeedAsync("CREATE SCHEMA sales;");
        foreach (var statement in SchemaRoundTrip.Script(_connector, original))
        {
            await target.SeedAsync(statement);
        }

        await using var copy = (await _connector.ConnectionFactory.OpenAsync(target.Options(readOnly: true), Ct)).Value;
        var again = (await _connector.SchemaReader.ReadAsync(copy, null, Ct)).Value;

        Assert.Equal(SchemaRoundTrip.Canonical(original), SchemaRoundTrip.Canonical(again));

        SchemaRoundTrip.AssertNoDifferences(original, again);

        var desired = SchemaRoundTrip.Extend(original);
        foreach (var statement in SchemaRoundTrip.SyncScript(_connector, desired, again))
        {
            await target.SeedAsync(statement);
        }

        await using var synced = (await _connector.ConnectionFactory.OpenAsync(target.Options(readOnly: true), Ct)).Value;
        SchemaRoundTrip.AssertNoDifferences(desired, (await _connector.SchemaReader.ReadAsync(synced, null, Ct)).Value);
    }

    [Fact]
    public async Task SchemaReader_FiltersBySchema()
    {
        var session = await OpenAsync(readOnly: true);

        Assert.Equal(2, (await _connector.SchemaReader.ReadAsync(session, "sales", Ct)).Value.Tables.Count);
        Assert.Empty((await _connector.SchemaReader.ReadAsync(session, "dbo", Ct)).Value.Tables);
    }

    [Theory]
    [InlineData("((0))", "0")]
    [InlineData("(N'Recife')", "N'Recife'")]
    [InlineData("(getdate())", "getdate()")]
    [InlineData("((1)+(2))", "(1)+(2)")]
    [InlineData(null, null)]
    public void UnwrapDefault_DropsTheRedundantParentheses(string? raw, string? expected) =>
        Assert.Equal(expected, SqlServerSchemaReader.UnwrapDefault(raw));

    [Fact]
    public async Task Monitoring_ListsSessionsWithTheCurrentOne_AndRunsTheLocksQuery()
    {
        var session = await OpenAsync();
        var monitoring = _connector.Monitoring!;

        var sessions = (await _connector.QueryExecutor.ExecuteAsync(session, monitoring.BuildSessionsCommand(), null, Ct)).Value;
        var set = sessions.ResultSets.Single();
        var names = set.Columns.Select(c => c.Name.ToLowerInvariant()).ToArray();
        foreach (var column in new[] { "session_id", "user_name", "state", "duration_seconds", "query_text", "is_current" })
        {
            Assert.Contains(column, names);
        }

        var rows = await ReadAsync(set);
        var current = Array.IndexOf(names, "is_current");
        Assert.Contains(rows, r => Convert.ToInt64(r[current], System.Globalization.CultureInfo.InvariantCulture) == 1);

        var locks = await _connector.QueryExecutor.ExecuteAsync(session, monitoring.BuildLocksCommand(), null, Ct);
        Assert.True(locks.IsSuccess, locks.Error?.Message);
    }

    [Fact]
    public async Task Monitoring_ReadsTheCounters()
    {
        var session = await OpenAsync();

        var run = (await _connector.QueryExecutor.ExecuteAsync(session, _connector.Monitoring!.BuildMetricsCommand(), null, Ct)).Value;
        var rows = await ReadAsync(run.ResultSets.Single());

        var metrics = rows.ToDictionary(r => Convert.ToString(r[0], System.Globalization.CultureInfo.InvariantCulture)!, r => Convert.ToDouble(r[1], System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(metrics["connections"] >= 1);
        Assert.True(metrics["database_size_bytes"] > 0);
        // LocalDB exposes no performance counters, so the cumulative ones are only checked when the server gives them.
        Assert.True(!metrics.TryGetValue("transactions_total", out var transactions) || transactions >= 0);
        Assert.All(rows, r => Assert.Contains(Convert.ToString(r[2], System.Globalization.CultureInfo.InvariantCulture), new[] { "instantaneous", "cumulative" }));
    }

    [Fact]
    public async Task Monitoring_ShowsThePlanWithoutRunningTheStatement_AndReadsTheStatistics()
    {
        var session = await OpenAsync();
        var monitoring = _connector.Monitoring!;
        var script = monitoring.BuildPlanScript("SELECT name FROM sys.objects WHERE object_id = 1").Value;

        foreach (var before in script.Before)
        {
            Assert.True((await _connector.QueryExecutor.ExecuteAsync(session, before, null, Ct)).IsSuccess);
        }

        var plan = await _connector.QueryExecutor.ExecuteAsync(session, script.Plan, null, Ct);
        foreach (var after in script.After)
        {
            await _connector.QueryExecutor.ExecuteAsync(session, after, null, Ct);
        }

        Assert.True(plan.IsSuccess, plan.Error?.Message);
        // With a table the server answers twice: the statement, then the tree of the plan.
        Assert.Equal(2, plan.Value.ResultSets.Count);
        Assert.Contains(await ReadAsync(plan.Value.ResultSets[^1]), r => Convert.ToString(r[0], System.Globalization.CultureInfo.InvariantCulture)!.Contains("|--", StringComparison.Ordinal));

        var findings = _connector.Monitoring!.BuildIndexFindingsCommand();
        if (findings is not null)
        {
            var read = await _connector.QueryExecutor.ExecuteAsync(session, findings, null, Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
        }

        var top = await _connector.QueryExecutor.ExecuteAsync(session, _connector.Monitoring!.BuildTopQueriesCommand(), null, Ct);
        Assert.True(top.IsSuccess, top.Error?.Message);
    }

    [Fact]
    public async Task Backup_VerifiesTheFile_AndRestoreBringsTheDataBack()
    {
        var backup = _connector.Backup!;
        var session = await OpenAsync();
        // The file lives on the machine of the server (a container in CI), so it goes to the server's own backup folder.
        var folder = Convert.ToString((await ReadAsync((await ExecuteAsync(session, "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(512))")).Value.ResultSets.Single()))[0][0], System.Globalization.CultureInfo.InvariantCulture)!;
        var file = folder.TrimEnd('/', '\\') + (folder.Contains('\\', StringComparison.Ordinal) ? "\\" : "/") + "mda-" + Guid.NewGuid().ToString("N") + ".bak";
        try
        {
            var name = Convert.ToString((await ReadAsync((await ExecuteAsync(session, "SELECT DB_NAME() AS database_name")).Value.ResultSets.Single()))[0][0], System.Globalization.CultureInfo.InvariantCulture);
            var before = await CountAsync(session);

            var script = backup.BuildBackup(name, file).Value;
            Assert.True((await ExecuteAsync(session, script.Main.Text)).IsSuccess);
            Assert.True((await ExecuteAsync(session, script.Verify!.Text)).IsSuccess);
            Assert.True((await ExecuteAsync(session, "DELETE FROM sales.customers WHERE email = N'bia@x'")).IsSuccess);
            Assert.Equal(before - 1, await CountAsync(session));

            var restore = backup.BuildRestore(name, file).Value;
            foreach (var step in restore.Before)
            {
                Assert.True((await ExecuteAsync(session, step.Text)).IsSuccess);
            }

            var restored = await ExecuteAsync(session, restore.Main.Text);
            foreach (var step in restore.After)
            {
                await ExecuteAsync(session, step.Text);
            }

            Assert.True(restored.IsSuccess, restored.Error?.ToString());
            var check = await OpenAsync();
            Assert.Equal(before, await CountAsync(check));
        }
        finally
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    private async Task<int> CountAsync(IDatabaseSession session) =>
        Convert.ToInt32((await ReadAsync((await ExecuteAsync(session, "SELECT count(*) FROM sales.customers")).Value.ResultSets.Single()))[0][0], System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Plans_AreReadAsATree()
    {
        var session = await OpenAsync(readOnly: true);

        var plan = await PlanProbe.ExplainAsync(_connector, session, "SELECT c.email FROM sales.customers c JOIN sales.regions r ON r.code = c.region WHERE c.score > 1", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ObjectName?.Contains("customers", StringComparison.OrdinalIgnoreCase) == true && n.EstimatedRows is not null);
    }

    [Fact]
    public async Task ReadOnly_AfterAPlan_StillRollsWritesBack()
    {
        var session = await OpenAsync(readOnly: true);
        await PlanProbe.ExplainAsync(_connector, session, "SELECT email FROM sales.customers", Ct);

        Assert.Equal("sqlserver.read_only", (await ExecuteAsync(session, "UPDATE sales.customers SET score = 0")).Error!.Code);
    }

    // What the script parameters send: a named marker with the value apart (ADR-MDA-067).
    [Fact]
    public async Task NamedParameter_IsBoundByTheDriver()
    {
        var session = await OpenAsync(readOnly: true);
        var command = new DatabaseCommand("SELECT email FROM sales.customers WHERE email = @e", new Dictionary<string, object?> { ["e"] = "ana@x" }, 30, true);

        var result = await _connector.QueryExecutor.ExecuteAsync(session, command, null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    // The statement really runs, and the steps say how many rows came out (ADR-MDA-068).
    [Fact]
    public async Task Measured_PlanCarriesWhatEachStepReallyDid()
    {
        var session = await OpenAsync(readOnly: true);

        var plan = await PlanProbe.MeasureAsync(_connector, session, "SELECT c.email FROM sales.customers c JOIN sales.regions r ON r.code = c.region WHERE c.score > 1", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ActualRows is > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Measured_PlanSurvivesAResultOverTheRowLimit(bool readOnly)
    {
        var session = await OpenAsync(readOnly: readOnly);

        var plan = await PlanProbe.MeasureAsync(_connector, session, "SELECT TOP (20000) a.object_id FROM sys.all_columns a CROSS JOIN sys.all_columns b", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ActualRows is > 0);
    }

    [Fact]
    public async Task Monitoring_ShowsWhoBlocksWhom_WithTheCommandOfTheIdleBlocker()
    {
        var holder = await OpenAsync();
        var waiter = await OpenAsync();
        var observer = await OpenAsync();
        var monitoring = _connector.Monitoring!;
        Assert.True((await ExecuteAsync(holder, "BEGIN TRANSACTION; UPDATE sales.regions SET code = code;")).IsSuccess);

        var blocked = ExecuteAsync(waiter, "UPDATE sales.regions SET code = code;");
        List<IReadOnlyList<object?>> rows = [];
        string[] names = [];
        for (var i = 0; i < 50 && rows.Count == 0; i++)
        {
            await Task.Delay(100, Ct);
            var set = (await _connector.QueryExecutor.ExecuteAsync(observer, monitoring.BuildLocksCommand(), null, Ct)).Value.ResultSets.Single();
            names = [.. set.Columns.Select(c => c.Name)];
            rows = await ReadAsync(set);
        }

        Assert.True((await ExecuteAsync(holder, "ROLLBACK;")).IsSuccess);
        Assert.True((await blocked).IsSuccess);

        var row = Assert.Single(rows);
        Assert.Contains("sales.regions", (string)row[Array.IndexOf(names, "blocker_query")]!, StringComparison.Ordinal);
        Assert.Equal("sleeping", row[Array.IndexOf(names, "blocker_state")]);
        var notices = await _connector.QueryExecutor.ExecuteAsync(observer, monitoring.BuildExtraLocksCommand()!, null, Ct);
        Assert.True(notices.IsSuccess, notices.Error?.Message);
    }

    private async Task<IDatabaseSession> OpenAsync(bool readOnly = false)
    {
        var session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(readOnly), Ct)).Value;
        _sessions.Add(session);
        return session;
    }

    private async Task<IReadOnlyList<DatabaseObject>> ChildrenAsync(IDatabaseSession session, string? parent) =>
        (await _connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(parent, null, null, 1000, null), Ct)).Value;

    private Task<Result<QueryExecutionResult>> ExecuteAsync(IDatabaseSession session, string sql) =>
        _connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);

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
