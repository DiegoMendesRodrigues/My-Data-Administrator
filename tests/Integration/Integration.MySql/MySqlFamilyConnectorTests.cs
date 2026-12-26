using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;
using MySqlConnector;

namespace MyDataAdministrator.IntegrationTests.MySql;

/// <summary>MySQL-family specifics beyond the contract suite, against a disposable database.</summary>
public abstract class MySqlFamilyConnectorTests : IAsyncLifetime
{
    private readonly string _database = "mda_it_" + Guid.NewGuid().ToString("N")[..12];
    private readonly List<IDatabaseSession> _sessions = [];
    private MySqlConnectionStringBuilder? _admin;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected abstract string Variable { get; }

    protected abstract IDatabaseConnector Connector { get; }

    protected string Database => _database;

    public async ValueTask InitializeAsync()
    {
        var connectionString = TestServers.ConnectionString(Variable, "integration tests");

        _admin = new MySqlConnectionStringBuilder(connectionString) { Pooling = false };
        await ExecuteAdminAsync(_admin.ConnectionString, $"CREATE DATABASE `{_database}`");
        await ExecuteAdminAsync(new MySqlConnectionStringBuilder(_admin.ConnectionString) { Database = _database }.ConnectionString, """
            CREATE TABLE regions (code CHAR(2) PRIMARY KEY);
            CREATE TABLE customers (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                email VARCHAR(200) NOT NULL,
                region CHAR(2) NULL,
                score DECIMAL(10,2) NULL,
                city VARCHAR(80) DEFAULT 'Recife',
                CONSTRAINT uq_customers_email UNIQUE (email),
                CONSTRAINT fk_customers_region FOREIGN KEY (region) REFERENCES regions (code) ON DELETE SET NULL,
                KEY ix_customers_city (city));
            CREATE VIEW v_customers AS SELECT email FROM customers;
            CREATE PROCEDURE touch() SELECT 1;
            CREATE FUNCTION add_one(a INT) RETURNS INT DETERMINISTIC RETURN a + 1;
            CREATE TRIGGER trg_customers BEFORE UPDATE ON customers FOR EACH ROW SET NEW.city = NEW.city;
            INSERT INTO regions VALUES ('PE');
            INSERT INTO customers (email, region, score) VALUES ('ana@x', 'PE', 9.5), ('bia@x', NULL, 7);
            """);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        if (_admin is not null)
        {
            await ExecuteAdminAsync(_admin.ConnectionString, $"DROP DATABASE IF EXISTS `{_database}`");
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Access_CreatesAUserThatCanLogIn_GrantsThroughARole_AndRemovesBoth()
    {
        var provider = Connector.AccessControl!;
        var mariaDb = Connector.Descriptor.Id == "mariadb";
        var user = "mda_" + _database[^8..] + "@%";
        var role = "mda_" + _database[^8..] + "_r" + (mariaDb ? string.Empty : "@%");
        const string Password = "Se'nha\\ Forte \"1\" !";
        var session = await OpenAsync();
        var sqlMode = (await RowsAsync(session, provider.BuildSettingsCommand()!))[0].Values.First() as string;

        async Task ApplyAsync(params AccessChange[] changes)
        {
            foreach (var step in provider.BuildScript(changes, sqlMode).Value)
            {
                var run = await Connector.QueryExecutor.ExecuteAsync(
                    session, new DatabaseCommand(step.Text, new Dictionary<string, object?>(), 30, false), null, Ct);
                Assert.True(run.IsSuccess, run.Error?.Message);
            }
        }

        await ApplyAsync(
            new(AccessChangeKind.CreatePrincipal, role, Options: new(false)),
            new(AccessChangeKind.CreatePrincipal, user, Options: new(true, ConnectionLimit: 5), Password: new(Password)));
        try
        {
            await ApplyAsync(
                new(AccessChangeKind.GrantRole, user, Role: role),
                new(AccessChangeKind.GrantPrivilege, role, ObjectType: "table", Schema: _database, Object: "customers", Privilege: "SELECT"),
                new(AccessChangeKind.GrantPrivilege, user, ObjectType: "database", Object: _database, Privilege: "INSERT"));

            var opened = await Connector.ConnectionFactory.TestAsync(
                Options() with { UserName = user[..^2], Secret = new SecretLease(Password.ToCharArray()) }, Ct);
            Assert.True(opened.IsSuccess, opened.Error?.Message);

            Assert.Contains(await RowsAsync(session, provider.BuildPrincipalsCommand()), r => (string)r["name"]! == user);
            Assert.Contains(await RowsAsync(session, provider.BuildMembershipsCommand()), r => (string)r["member_name"]! == user);
            var grants = await RowsAsync(session, provider.BuildPrivilegesCommand(user, null));
            Assert.Contains(grants, r => (string)r["privilege"]! == "INSERT");
            Assert.Contains(grants, r => (string)r["privilege"]! == "SELECT");

            await ApplyAsync(
                new(AccessChangeKind.AlterPrincipal, user, Options: new(false)),
                new(AccessChangeKind.RevokeRole, user, Role: role));
        }
        finally
        {
            await ApplyAsync(new(AccessChangeKind.DropPrincipal, user), new(AccessChangeKind.DropPrincipal, role));
        }
    }

    private async Task<List<Dictionary<string, object?>>> RowsAsync(IDatabaseSession session, DatabaseCommand command)
    {
        var run = await Connector.QueryExecutor.ExecuteAsync(session, command, null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
        var set = run.Value.ResultSets[0];
        var rows = new List<Dictionary<string, object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(set.Columns.Select((c, i) => (c.Name, row[i])).ToDictionary(c => c.Name, c => c.Item2, StringComparer.Ordinal));
        }

        return rows;
    }

    [Fact]
    public async Task Test_ReportsDatabaseAndVersion()
    {
        var info = (await Connector.ConnectionFactory.TestAsync(Options(), Ct)).Value;

        Assert.StartsWith(_database + "@", info.ServerIdentity, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(info.ServerVersion));
    }

    [Fact]
    public async Task WrongPassword_IsAuthenticationErrorWithoutThePassword()
    {
        var result = await Connector.ConnectionFactory.TestAsync(Options() with { Secret = new SecretLease("wrong-pass-91c2".ToCharArray()) }, Ct);

        Assert.Equal(ErrorCategory.Authentication, result.Error!.Category);
        Assert.DoesNotContain("wrong-pass-91c2", result.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Metadata_ListsDatabasesObjectsAndTableChildren()
    {
        var session = await OpenAsync();

        var schemas = await ChildrenAsync(session, null);
        Assert.Contains(_database, schemas.Select(s => s.Name));
        Assert.DoesNotContain("mysql", schemas.Select(s => s.Name));

        var objects = await ChildrenAsync(session, $"schema/{_database}");
        Assert.Equal(DatabaseObjectKind.Table, objects.Single(o => o.Name == "customers").Kind);
        Assert.Equal(DatabaseObjectKind.View, objects.Single(o => o.Name == "v_customers").Kind);
        Assert.Equal(DatabaseObjectKind.Procedure, objects.Single(o => o.Name == "touch").Kind);
        Assert.Equal(DatabaseObjectKind.Function, objects.Single(o => o.Name == "add_one").Kind);

        var children = await ChildrenAsync(session, $"table/{_database}/customers");
        var id = children.Single(c => c.Name == "id");
        Assert.Equal((true, false), (id.IsPrimaryKey, id.IsNullable));
        Assert.StartsWith("bigint", id.DataType, StringComparison.Ordinal); // MariaDB keeps the display width: bigint(20).
        Assert.Equal("decimal(10,2)", children.Single(c => c.Name == "score").DataType);
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Index && c.Name == "ix_customers_city");
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Constraint && c.Name == "fk_customers_region");
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Trigger && c.Name == "trg_customers");
    }

    [Fact]
    public async Task SchemaReader_ReadsTheCurrentDatabase_WithoutAServerGeneratedForeignKeyIndex()
    {
        var session = await OpenAsync(readOnly: true);

        var snapshot = (await Connector.SchemaReader.ReadAsync(session, null, Ct)).Value;

        Assert.Equal(Connector.Descriptor.Id, snapshot.Dialect);
        Assert.Equal(Database, snapshot.DatabaseName);
        Assert.Equal(["customers", "regions"], snapshot.Tables.Select(t => t.Name));
        Assert.All(snapshot.Tables, t => Assert.Null(t.Schema));
        var customers = snapshot.Tables[0];
        Assert.Equal(["id", "email", "region", "score", "city"], customers.Columns.Select(c => c.Name));
        Assert.Equal((AdminColumnType.BigInteger, false, true), (customers.Columns[0].PortableType, customers.Columns[0].IsNullable, customers.Columns[0].IsIdentity));
        Assert.Equal(("varchar(200)", AdminColumnType.Text, 200), (customers.Columns[1].NativeType, customers.Columns[1].PortableType, customers.Columns[1].Length));
        Assert.Equal(("decimal(10,2)", 10, 2), (customers.Columns[3].NativeType, customers.Columns[3].Precision, customers.Columns[3].Scale));
        Assert.Equal("'Recife'", customers.Columns[4].DefaultValue);
        Assert.Equal(["id"], customers.PrimaryKey!.Columns);
        Assert.Equal("uq_customers_email", Assert.Single(customers.UniqueKeys).Name);
        var fk = Assert.Single(customers.ForeignKeys);
        Assert.Equal(("fk_customers_region", "regions", "SET NULL"), (fk.Name, fk.ReferencedTable, fk.OnDelete));
        Assert.Contains(fk.OnUpdate, new[] { "NO ACTION", "RESTRICT" }); // MariaDB reports the default as RESTRICT.
        Assert.Equal(["region"], fk.Columns);
        Assert.Equal(["code"], fk.ReferencedColumns);
        Assert.Equal("ix_customers_city", Assert.Single(customers.Indexes).Name);
        Assert.Empty(snapshot.Tables[1].Indexes);
    }

    [Fact]
    public async Task RoundTrip_ModelToDdlToEmptyDatabaseToModel_IsTheSameModel()
    {
        var original = (await Connector.SchemaReader.ReadAsync(await OpenAsync(readOnly: true), null, Ct)).Value;
        var copyName = Database + "_copy";
        await ExecuteAdminAsync(_admin!.ConnectionString, $"CREATE DATABASE `{copyName}`");
        try
        {
            var copyConnection = new MySqlConnectionStringBuilder(_admin.ConnectionString) { Database = copyName }.ConnectionString;
            foreach (var statement in SchemaRoundTrip.Script(Connector, original))
            {
                await ExecuteAdminAsync(copyConnection, statement);
            }

            var again = (await Connector.SchemaReader.ReadAsync(await OpenAsync(readOnly: true), copyName, Ct)).Value;

            Assert.Equal(SchemaRoundTrip.Canonical(original), SchemaRoundTrip.Canonical(again));

            SchemaRoundTrip.AssertNoDifferences(original, again);

            var desired = SchemaRoundTrip.Extend(original);
            foreach (var statement in SchemaRoundTrip.SyncScript(Connector, desired, again))
            {
                await ExecuteAdminAsync(copyConnection, statement);
            }

            var synced = (await Connector.SchemaReader.ReadAsync(await OpenAsync(readOnly: true), copyName, Ct)).Value;
            SchemaRoundTrip.AssertNoDifferences(desired, synced);
        }
        finally
        {
            await ExecuteAdminAsync(_admin.ConnectionString, $"DROP DATABASE IF EXISTS `{copyName}`");
        }
    }

    [Fact]
    public async Task SchemaReader_FiltersBySchema()
    {
        var session = await OpenAsync(readOnly: true);

        Assert.Equal(2, (await Connector.SchemaReader.ReadAsync(session, Database, Ct)).Value.Tables.Count);
        Assert.Empty((await Connector.SchemaReader.ReadAsync(session, "mda_missing_db", Ct)).Value.Tables);
    }

    [Theory]
    [InlineData("Recife", "", "varchar", false, "'Recife'")]
    [InlineData("O'Neil", "", "varchar", false, "'O''Neil'")]
    [InlineData("0", "", "int", false, "0")]
    [InlineData("uuid()", "DEFAULT_GENERATED", "varchar", false, "uuid()")]
    [InlineData("'Recife'", "", "varchar", true, "'Recife'")]
    [InlineData("NULL", "", "varchar", true, null)]
    [InlineData(null, "", "varchar", false, null)]
    public void DefaultOf_NormalizesTheLiteralOfEachServer(string? raw, string extra, string dataType, bool mariaDb, string? expected) =>
        Assert.Equal(expected, MySqlFamilySchemaReader.DefaultOf(raw, extra, dataType, mariaDb));

    [Fact]
    public async Task CreateScripts_ComeFromTheServer()
    {
        var session = await OpenAsync();
        var metadata = Connector.MetadataProvider;

        var table = (await metadata.GetCreateScriptAsync(session, $"table/{_database}/customers", Ct)).Value;
        Assert.StartsWith("CREATE TABLE `customers`", table, StringComparison.Ordinal);
        Assert.Contains("FOREIGN KEY (`region`) REFERENCES `regions` (`code`) ON DELETE SET NULL", table, StringComparison.Ordinal);
        Assert.StartsWith("CREATE ", (await metadata.GetCreateScriptAsync(session, $"view/{_database}/v_customers", Ct)).Value, StringComparison.Ordinal);
        Assert.Contains("PROCEDURE `touch`", (await metadata.GetCreateScriptAsync(session, $"procedure/{_database}/touch", Ct)).Value, StringComparison.Ordinal);
        Assert.Matches("TRIGGER `?trg_customers`? BEFORE UPDATE", (await metadata.GetCreateScriptAsync(session, $"trigger/{_database}/customers/trg_customers", Ct)).Value); // MariaDB leaves it unquoted.
        Assert.Equal(
            $"ALTER TABLE `{_database}`.`customers` ADD KEY `ix_customers_city` (`city`);",
            (await metadata.GetCreateScriptAsync(session, $"index/{_database}/customers/ix_customers_city", Ct)).Value);
        Assert.StartsWith(
            $"ALTER TABLE `{_database}`.`customers` ADD CONSTRAINT `fk_customers_region` FOREIGN KEY",
            (await metadata.GetCreateScriptAsync(session, $"constraint/{_database}/customers/fk_customers_region", Ct)).Value,
            StringComparison.Ordinal);
        Assert.True((await metadata.GetCreateScriptAsync(session, $"column/{_database}/customers/id", Ct)).IsUnsupported);
        Assert.Equal(ErrorCategory.NotFound, (await metadata.GetCreateScriptAsync(session, $"table/{_database}/nope", Ct)).Error!.Category);
    }

    [Fact]
    public async Task ReadOnly_ServerRejectsWrites()
    {
        var session = await OpenAsync(readOnly: true);

        Assert.True((await ExecuteAsync(session, "SELECT COUNT(*) FROM customers")).IsSuccess);
        var update = await ExecuteAsync(session, "UPDATE customers SET score = 0");
        Assert.Equal((ErrorCategory.Authorization, $"{Connector.Descriptor.Id}.1792"), (update.Error!.Category, update.Error.Code));
    }

    [Fact]
    public async Task UserVariablesAndParametersWorkTogether()
    {
        var session = await OpenAsync();

        var result = await Connector.QueryExecutor.ExecuteAsync(
            session,
            new DatabaseCommand("SET @base = 10; SELECT @base + @n", new Dictionary<string, object?> { ["n"] = 5 }, 30, false),
            null,
            Ct);

        Assert.Equal(15L, Convert.ToInt64((await ReadAsync(result.Value.ResultSets.Single())).Single()[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Errors_AreMappedByNumber()
    {
        var session = await OpenAsync();

        Assert.Equal(ErrorCategory.Syntax, (await ExecuteAsync(session, "SELEC 1")).Error!.Category);
        Assert.Equal(ErrorCategory.Constraint, (await ExecuteAsync(session, "INSERT INTO customers (email) VALUES ('ana@x')")).Error!.Category);
        Assert.Equal(ErrorCategory.NotFound, (await Connector.ConnectionFactory.TestAsync(Options() with { DatabaseOrCatalog = "mda_missing_db" }, Ct)).Error!.Category);
    }

    [Fact]
    public async Task LargeResult_IsTruncatedAndTheSessionStaysUsable()
    {
        var session = await OpenAsync();

        var result = (await ExecuteAsync(session, """
            SELECT a.n FROM (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9 UNION ALL SELECT 10) a
            CROSS JOIN (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9 UNION ALL SELECT 10) b
            CROSS JOIN (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9 UNION ALL SELECT 10) c
            CROSS JOIN (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9 UNION ALL SELECT 10) d
            CROSS JOIN (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9 UNION ALL SELECT 10) e
            """)).Value;

        Assert.Equal(AdoNetProvider.MaxBufferedRowsPerSet, (await ReadAsync(result.ResultSets.Single())).Count);
        Assert.True((await ExecuteAsync(session, "SELECT 1")).IsSuccess);
    }

    protected ConnectionOptions Options(bool readOnly = false) =>
        new(
            $"{_admin!.Server}:{_admin.Port}",
            _database,
            _admin.UserID,
            new SecretLease(_admin.Password.ToCharArray()),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(10),
            new Dictionary<string, string>());

    [Fact]
    public async Task Monitoring_ListsSessionsWithTheCurrentOne_AndRunsTheLocksQuery()
    {
        var session = await OpenAsync();
        var monitoring = Connector.Monitoring!;

        var sessions = (await Connector.QueryExecutor.ExecuteAsync(session, monitoring.BuildSessionsCommand(), null, Ct)).Value;
        var set = sessions.ResultSets.Single();
        var names = set.Columns.Select(c => c.Name.ToLowerInvariant()).ToArray();
        foreach (var column in new[] { "session_id", "user_name", "state", "duration_seconds", "query_text", "is_current" })
        {
            Assert.Contains(column, names);
        }

        var rows = await ReadAsync(set);
        var current = Array.IndexOf(names, "is_current");
        Assert.Contains(rows, r => Convert.ToInt64(r[current], System.Globalization.CultureInfo.InvariantCulture) == 1);

        var locks = await Connector.QueryExecutor.ExecuteAsync(session, monitoring.BuildLocksCommand(), null, Ct);
        Assert.True(locks.IsSuccess, locks.Error?.Message);
        var metadata = await Connector.QueryExecutor.ExecuteAsync(session, monitoring.BuildExtraLocksCommand()!, null, Ct);
        Assert.True(metadata.IsSuccess, metadata.Error?.Message);
    }

    [Fact]
    public async Task Monitoring_ReadsTheCounters()
    {
        var session = await OpenAsync();

        var run = (await Connector.QueryExecutor.ExecuteAsync(session, Connector.Monitoring!.BuildMetricsCommand(), null, Ct)).Value;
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
        var monitoring = Connector.Monitoring!;
        var script = monitoring.BuildPlanScript("SELECT 1").Value;

        foreach (var before in script.Before)
        {
            Assert.True((await Connector.QueryExecutor.ExecuteAsync(session, before, null, Ct)).IsSuccess);
        }

        var plan = await Connector.QueryExecutor.ExecuteAsync(session, script.Plan, null, Ct);
        foreach (var after in script.After)
        {
            await Connector.QueryExecutor.ExecuteAsync(session, after, null, Ct);
        }

        Assert.True(plan.IsSuccess, plan.Error?.Message);
        Assert.NotEmpty(await ReadAsync(plan.Value.ResultSets.Single()));
        // The digest and unused-index views depend on performance_schema, which a server may turn off: only the plan is required.
    }

    [Fact]
    public async Task Plans_AreReadAsATree()
    {
        var session = await OpenAsync();

        var plan = await PlanProbe.ExplainAsync(Connector, session, "SELECT * FROM customers c JOIN regions r ON r.code = c.region", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ObjectName is "c" or "r" or "customers" or "regions");
    }

    // The statement really runs, and the steps say how many rows came out (ADR-MDA-068).
    [Fact]
    public async Task Measured_PlanCarriesWhatEachStepReallyDid()
    {
        var session = await OpenAsync(readOnly: true);

        var plan = await PlanProbe.MeasureAsync(Connector, session, "SELECT * FROM customers c JOIN regions r ON r.code = c.region", Ct);

        Assert.Contains(PlanProbe.All(plan), n => n.ActualRows is > 0);
    }

    // The stored form is SRID plus WKB with X the longitude; MySQL takes the axis order of 4326 as latitude first unless told.
    [Fact]
    public async Task Geometries_AreReadWithLongitudeAsX()
    {
        var session = await OpenAsync();
        var axisOrder = Connector.Descriptor.Id == "mariadb" ? string.Empty : ", 'axis-order=long-lat'";

        var result = await ExecuteAsync(session, $"SELECT ST_GeomFromText('POINT(-46.63 -23.55)', 4326{axisOrder}), ST_GeomFromText('LINESTRING(0 0,1 2)'), CAST(NULL AS BINARY)");

        Assert.True(result.IsSuccess, result.Error?.Message);
        var row = Assert.Single(await ReadAsync(result.Value.ResultSets.Single()));
        Assert.Equal("SRID=4326;POINT(-46.63 -23.55)", Assert.IsType<SpatialValue>(row[0]).ToString());
        Assert.Equal("LINESTRING(0 0,1 2)", Assert.IsType<SpatialValue>(row[1]).ToString());
    }

    private async Task<IDatabaseSession> OpenAsync(bool readOnly = false)
    {
        var session = (await Connector.ConnectionFactory.OpenAsync(Options(readOnly), Ct)).Value;
        _sessions.Add(session);
        return session;
    }

    private async Task<IReadOnlyList<DatabaseObject>> ChildrenAsync(IDatabaseSession session, string? parent) =>
        (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(parent, null, null, 1000, null), Ct)).Value;

    private Task<Result<QueryExecutionResult>> ExecuteAsync(IDatabaseSession session, string sql) =>
        Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);

    private static async Task<List<IReadOnlyList<object?>>> ReadAsync(QueryResultSet set)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }

    private static async Task ExecuteAdminAsync(string connectionString, string sql)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}

/// <summary>Runs the MySQL-family tests against MySQL (<c>MDA_TEST_MYSQL</c>).</summary>
public sealed class MySqlConnectorTests : MySqlFamilyConnectorTests
{
    protected override string Variable => "MDA_TEST_MYSQL";

    protected override IDatabaseConnector Connector { get; } = new MySqlServerConnector(TimeProvider.System);
}

/// <summary>Runs the MySQL-family tests against MariaDB (<c>MDA_TEST_MARIADB</c>).</summary>
public sealed class MariaDbConnectorTests : MySqlFamilyConnectorTests
{
    protected override string Variable => "MDA_TEST_MARIADB";

    protected override IDatabaseConnector Connector { get; } = new MariaDbConnector(TimeProvider.System);

    [Fact]
    public async Task Sequences_AreListedAndScripted()
    {
        await using var session = (await Connector.ConnectionFactory.OpenAsync(Options(), Ct)).Value;
        var created = await Connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("CREATE SEQUENCE invoice_no START WITH 1000 INCREMENT BY 5", new Dictionary<string, object?>(), 30, false), null, Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);

        var objects = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery($"schema/{Database}", DatabaseObjectKind.Sequence, null, 10, null), Ct)).Value;
        var sequence = Assert.Single(objects);
        Assert.Contains("increment by 5", (await Connector.MetadataProvider.GetCreateScriptAsync(session, sequence.Id, Ct)).Value, StringComparison.OrdinalIgnoreCase);
    }
}
