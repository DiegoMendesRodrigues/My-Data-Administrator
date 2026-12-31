using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>PostgreSQL specifics beyond the contract suite, against a disposable database.</summary>
public sealed class PostgreSqlConnectorTests : IAsyncLifetime
{
    private readonly PostgreSqlServer _server = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private readonly List<IDatabaseSession> _sessions = [];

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
                score numeric(10,2) CHECK (score >= 0));
            CREATE INDEX ix_customers_city ON sales.customers (city);
            CREATE VIEW sales.v_customers AS SELECT email FROM sales.customers;
            CREATE MATERIALIZED VIEW sales.mv_cities AS SELECT city, count(*) AS n FROM sales.customers GROUP BY city;
            CREATE SEQUENCE sales.invoice_no START 1000 INCREMENT 5;
            CREATE FUNCTION sales.add(a integer, b integer) RETURNS integer LANGUAGE sql AS 'SELECT a + b';
            CREATE FUNCTION sales.touch() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RETURN NEW; END';
            CREATE TRIGGER trg_touch BEFORE UPDATE ON sales.customers FOR EACH ROW EXECUTE FUNCTION sales.touch();
            INSERT INTO sales.customers (email, city, score) VALUES ('ana@x', 'Recife', 9.5), ('bia@x', NULL, 7);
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
        var result = await _connector.ConnectionFactory.TestAsync(_server.Options(password: "wrong-pass-91c2"), Ct);

        Assert.Equal(ErrorCategory.Authentication, result.Error!.Category);
        Assert.DoesNotContain("wrong-pass-91c2", result.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingDatabase_IsNotFound()
    {
        var result = await _connector.ConnectionFactory.TestAsync(_server.Options() with { DatabaseOrCatalog = "mda_missing_db" }, Ct);

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }

    [Fact]
    public async Task Metadata_ListsEveryObjectKind()
    {
        var session = await OpenAsync();
        var metadata = _connector.MetadataProvider;

        var schemas = await ChildrenAsync(session, null);
        Assert.Contains("sales", schemas.Select(s => s.Name));
        Assert.DoesNotContain("pg_catalog", schemas.Select(s => s.Name));

        var objects = await ChildrenAsync(session, "schema/sales");
        Assert.Equal(DatabaseObjectKind.Table, objects.Single(o => o.Name == "customers").Kind);
        Assert.Equal(DatabaseObjectKind.View, objects.Single(o => o.Name == "v_customers").Kind);
        Assert.Equal(DatabaseObjectKind.MaterializedView, objects.Single(o => o.Name == "mv_cities").Kind);
        Assert.Equal(DatabaseObjectKind.Sequence, objects.Single(o => o.Name == "invoice_no").Kind);
        Assert.DoesNotContain(objects, o => o.Name == "customers_id_seq");
        Assert.Equal(DatabaseObjectKind.Function, objects.Single(o => o.Name == "add(a integer, b integer)").Kind);

        var children = await ChildrenAsync(session, "table/sales/customers");
        var id = children.Single(c => c.Name == "id");
        Assert.Equal((true, false, "bigint"), (id.IsPrimaryKey, id.IsNullable, id.DataType));
        Assert.Equal("character varying(80)", children.Single(c => c.Name == "city").DataType);
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Index && c.Name == "ix_customers_city");
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Constraint && c.Name == "customers_email_key");
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Trigger && c.Name == "trg_touch");

        var search = await metadata.GetChildrenAsync(session, new MetadataQuery("schema/sales", null, "CUST", 50, null), Ct);
        Assert.Equal(["customers", "v_customers"], search.Value.Select(o => o.Name));
        var page = await metadata.GetChildrenAsync(session, new MetadataQuery("schema/sales", null, null, 2, "2"), Ct);
        Assert.Equal(2, page.Value.Count);
    }

    [Fact]
    public async Task CreateScripts_RebuildTheObjects()
    {
        var session = await OpenAsync();
        var metadata = _connector.MetadataProvider;

        var table = (await metadata.GetCreateScriptAsync(session, "table/sales/customers", Ct)).Value;
        Assert.Contains("CREATE TABLE \"sales\".\"customers\"", table, StringComparison.Ordinal);
        Assert.Contains("DEFAULT 'Recife'", table, StringComparison.Ordinal);
        Assert.Contains("\"id\" bigint GENERATED ALWAYS AS IDENTITY NOT NULL", table, StringComparison.Ordinal);
        Assert.Contains("PRIMARY KEY (id)", table, StringComparison.Ordinal);
        Assert.Contains("CREATE INDEX ix_customers_city", table, StringComparison.Ordinal);

        // The rebuilt table script runs in another schema.
        var copy = table.Replace("\"sales\".\"customers\"", "copy.customers", StringComparison.Ordinal)
            .Replace("ON sales.customers", "ON copy.customers", StringComparison.Ordinal)
            .Replace("ix_customers_city", "ix_copy_city", StringComparison.Ordinal);
        Assert.True((await ExecuteAsync(session, "CREATE SCHEMA copy; " + copy)).IsSuccess, copy);

        Assert.StartsWith("CREATE VIEW", (await metadata.GetCreateScriptAsync(session, "view/sales/v_customers", Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE MATERIALIZED VIEW", (await metadata.GetCreateScriptAsync(session, "materializedview/sales/mv_cities", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("INCREMENT BY 5", (await metadata.GetCreateScriptAsync(session, "sequence/sales/invoice_no", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("CREATE OR REPLACE FUNCTION sales.add", (await metadata.GetCreateScriptAsync(session, RelationalObjectId.Create(DatabaseObjectKind.Function, "sales", "add(a integer, b integer)").Value, Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("CREATE TRIGGER trg_touch", (await metadata.GetCreateScriptAsync(session, "trigger/sales/customers/trg_touch", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("UNIQUE (email)", (await metadata.GetCreateScriptAsync(session, "constraint/sales/customers/customers_email_key", Ct)).Value, StringComparison.Ordinal);
        Assert.True((await metadata.GetCreateScriptAsync(session, "column/sales/customers/id", Ct)).IsUnsupported);
        Assert.Equal(ErrorCategory.NotFound, (await metadata.GetCreateScriptAsync(session, "table/sales/nope", Ct)).Error!.Category);
    }

    [Fact]
    public async Task Values_OfCommonTypesAreReadable()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, """
            SELECT '7d444840-9dc0-11d1-b245-5ffdce74fad2'::uuid, '{"a":1}'::jsonb, ARRAY[1,2,3], 12345678901234567890123456789012345678.5::numeric,
                   '2026-12-19 10:00:00+00'::timestamptz, '\x0102'::bytea, '[1,5)'::int4range, NULL::text
            """)).Value;

        var row = Assert.Single(await ReadAsync(result.ResultSets.Single()));
        Assert.Equal(Guid.Parse("7d444840-9dc0-11d1-b245-5ffdce74fad2"), row[0]);
        Assert.Equal("{\"a\": 1}", row[1]);
        Assert.Equal("{1,2,3}", row[2]);
        Assert.NotNull(row[3]);
        Assert.Equal(new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc), row[4]);
        Assert.Equal(new byte[] { 1, 2 }, row[5]);
        Assert.NotNull(row[6]);
        Assert.Null(row[7]);
    }

    [Fact]
    public async Task Errors_AreMappedBySqlState()
    {
        var session = await OpenAsync();

        Assert.Equal(ErrorCategory.Syntax, (await ExecuteAsync(session, "SELEC 1")).Error!.Category);
        Assert.Equal(ErrorCategory.Constraint, (await ExecuteAsync(session, "INSERT INTO sales.customers (email) VALUES ('ana@x')")).Error!.Category);
        Assert.Equal(ErrorCategory.Conversion, (await ExecuteAsync(session, "SELECT 1/0")).Error!.Category);
        var readOnly = await ExecuteAsync(await OpenAsync(readOnly: true), "DELETE FROM sales.customers");
        Assert.Equal((ErrorCategory.Authorization, "postgresql.25006"), (readOnly.Error!.Category, readOnly.Error.Code));
    }

    [Fact]
    public async Task LargeResult_IsTruncatedAndTheSessionStaysUsable()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, "SELECT g FROM generate_series(1, 2000000) g")).Value;

        Assert.Equal(AdoNetProvider.MaxBufferedRowsPerSet, (await ReadAsync(result.ResultSets.Single())).Count);
        Assert.Null(result.RowsAffected);
        Assert.True((await ExecuteAsync(session, "SELECT 1")).IsSuccess);
    }

    [Fact]
    public async Task CancelInsideTransaction_ThenRollbackRecovers()
    {
        var session = await OpenAsync();
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions("REPEATABLE READ", false), Ct)).IsSuccess);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var cancelled = await _connector.QueryExecutor.ExecuteAsync(session, Command("SELECT pg_sleep(30)"), null, cts.Token);

        Assert.True(cancelled.IsCancelled);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
        Assert.True((await ExecuteAsync(session, "SELECT count(*) FROM sales.customers")).IsSuccess);
    }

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
        Assert.True(metrics["transactions_total"] >= 0);
        Assert.All(rows, r => Assert.Contains(Convert.ToString(r[2], System.Globalization.CultureInfo.InvariantCulture), new[] { "instantaneous", "cumulative" }));
    }

    [Fact]
    public async Task Monitoring_ShowsThePlanWithoutRunningTheStatement_AndReadsTheStatistics()
    {
        var session = await OpenAsync();
        var monitoring = _connector.Monitoring!;
        var script = monitoring.BuildPlanScript("SELECT 1").Value;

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
        Assert.NotEmpty(await ReadAsync(plan.Value.ResultSets.Single()));

        var findings = _connector.Monitoring!.BuildIndexFindingsCommand();
        if (findings is not null)
        {
            var read = await _connector.QueryExecutor.ExecuteAsync(session, findings, null, Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
        }

    }

    [Fact]
    public async Task Plans_AreReadAsATree()
    {
        var session = await OpenAsync();

        var plan = await PlanProbe.ExplainAsync(_connector, session, "SELECT * FROM sales.customers c JOIN sales.customers d ON d.id = c.id", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ObjectName?.Contains("customers", StringComparison.OrdinalIgnoreCase) == true && n.EstimatedRows is not null);
    }

    // The statement really runs, and the steps say how many rows came out (ADR-MDA-068).
    [Fact]
    public async Task Measured_PlanCarriesWhatEachStepReallyDid()
    {
        var session = await OpenAsync(readOnly: true);

        var plan = await PlanProbe.MeasureAsync(_connector, session, "SELECT * FROM sales.customers c JOIN sales.customers d ON d.id = c.id", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ActualRows is > 0);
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
        _connector.QueryExecutor.ExecuteAsync(session, Command(sql), null, Ct);

    private static DatabaseCommand Command(string sql) => new(sql, new Dictionary<string, object?>(), 30, false);

    private static async Task<List<IReadOnlyList<object?>>> ReadAsync(QueryResultSet set)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }

    // The checks before a command read a backslash as an ordinary character; the server must read it the same way.
    [Fact]
    public async Task ADatabaseThatEscapesWithTheBackslash_IsReadTheStandardWay()
    {
        await _server.SeedAsync($"ALTER DATABASE {_server.Database} SET standard_conforming_strings = off");

        var result = (await ExecuteAsync(await OpenAsync(), "SELECT 'a\\' AS v")).Value;

        Assert.Equal("a\\", Assert.Single(await ReadAsync(result.ResultSets.Single()))[0]);
    }
}
