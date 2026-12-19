using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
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
        var connectionString = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Skip($"{Variable} is not set: no server for the integration tests.");
        }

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
