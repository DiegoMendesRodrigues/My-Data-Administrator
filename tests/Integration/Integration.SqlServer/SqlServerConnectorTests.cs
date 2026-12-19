using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Databases;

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
        Assert.True(select.IsSuccess, select.Error + "\n" + await DiagnoseReadAsync());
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

    // Temporary diagnostic: which log records a plain read writes on the CI server.
    private async Task<string> DiagnoseReadAsync()
    {
        var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_server.Admin.ConnectionString) { InitialCatalog = _server.Database };
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = connection.BeginTransaction();
        var text = new System.Text.StringBuilder();
        foreach (var sql in new[]
        {
            "SELECT @@VERSION, is_query_store_on, is_accelerated_database_recovery_on, is_read_committed_snapshot_on, snapshot_isolation_state, is_auto_create_stats_on, is_auto_update_stats_on FROM sys.databases WHERE database_id = DB_ID()",
            "SELECT COUNT(*) FROM sales.customers",
            "SELECT dt.database_id, dt.database_transaction_type, dt.database_transaction_state, dt.database_transaction_log_record_count FROM sys.dm_tran_database_transactions dt JOIN sys.dm_tran_session_transactions st ON st.transaction_id = dt.transaction_id WHERE st.session_id = @@SPID",
            "SELECT [Operation], [Context], [AllocUnitName] FROM fn_dblog(NULL, NULL) WHERE [Transaction ID] IN (SELECT [Transaction ID] FROM fn_dblog(NULL, NULL) WHERE [Xact ID] = CURRENT_TRANSACTION_ID()) OR [Xact ID] = CURRENT_TRANSACTION_ID()",
        })
        {
            await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection, transaction);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                text.AppendLine(string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i))));
            }
        }

        return text.ToString();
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
        Assert.Equal("<geography>", row[5]);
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
