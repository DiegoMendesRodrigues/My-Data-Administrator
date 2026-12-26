using System.Data.Common;
using System.Globalization;
using DuckDB.NET.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.TestSupport;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The generator of fictitious data (RF-MDA-036, ADR-MDA-077) against real databases.</summary>
public sealed partial class DesktopCompositionTests
{
    // Three levels of empty tables, a link table, one to one, a self reference and, where the database takes it, a cycle.
    private static string GenerationSchema(string identity, string moment) => $"""
        CREATE TABLE customers (id {identity}, name VARCHAR(60) NOT NULL, email VARCHAR(80) NOT NULL UNIQUE, cpf VARCHAR(14), city VARCHAR(40), born DATE);
        CREATE TABLE profiles (customer_id INTEGER NOT NULL PRIMARY KEY REFERENCES customers (id), nickname VARCHAR(20) NOT NULL UNIQUE);
        CREATE TABLE products (code INTEGER NOT NULL PRIMARY KEY, label VARCHAR(30) NOT NULL, price DECIMAL(10,2) NOT NULL, active INTEGER NOT NULL);
        CREATE TABLE orders (id {identity}, customer_id INTEGER NOT NULL REFERENCES customers (id), placed {moment} NOT NULL, note VARCHAR(10));
        CREATE TABLE order_items (order_id INTEGER NOT NULL REFERENCES orders (id), product_code INTEGER NOT NULL REFERENCES products (code),
            quantity INTEGER NOT NULL, PRIMARY KEY (order_id, product_code));
        """;

    private const string SelfSchema = "CREATE TABLE staff (id INTEGER NOT NULL PRIMARY KEY, name VARCHAR(40) NOT NULL, manager_id INTEGER REFERENCES staff (id));";

    private static readonly string[] Orphans =
    [
        "SELECT COUNT(*) FROM profiles p LEFT JOIN customers c ON c.id = p.customer_id WHERE c.id IS NULL",
        "SELECT COUNT(*) FROM orders o LEFT JOIN customers c ON c.id = o.customer_id WHERE c.id IS NULL",
        "SELECT COUNT(*) FROM order_items i LEFT JOIN orders o ON o.id = i.order_id WHERE o.id IS NULL",
        "SELECT COUNT(*) FROM order_items i LEFT JOIN products p ON p.code = i.product_code WHERE p.code IS NULL",
    ];

    private static GenerationTableChoice Rows(string name, int rows, string? schema = null) => new(schema, name, Rows: rows);

    private async Task<GenerationReportDto> GenerateAsync(GenerationRequest request, IProgress<OperationProgress>? progress = null, CancellationToken? token = null)
    {
        var asked = await RunAsync<IGenerateDataUseCase, Result<GenerationReportDto>>(u => u.ExecuteAsync(request, null, Ct));
        Assert.True(asked.IsSuccess, asked.Error?.Message);
        Assert.NotNull(asked.Value.Confirmation);
        Assert.Empty(asked.Value.Results);
        var done = await RunAsync<IGenerateDataUseCase, Result<GenerationReportDto>>(u => u.ExecuteAsync(
            request with { ConfirmationToken = asked.Value.Confirmation!.Token }, progress, token ?? Ct));
        Assert.True(done.IsSuccess, done.Error?.Message);
        return done.Value;
    }

    private static string Failures(GenerationReportDto report) =>
        string.Join("; ", report.Results.Select(r => $"{r.Table} {r.Status} {r.ErrorCode} {r.Message}")
            .Concat(report.Plan.Tables.Where(t => t.Blocked is not null).Select(t => $"{t.Name} {t.Blocked!.Code} {t.Blocked.Detail}")));

    private async Task AssertGenerationAsync(Guid session, Func<DbConnection> connect, string? schema = null, string itemsName = "order_items")
    {
        var request = new GenerationRequest(session, [Rows(itemsName, 300, schema), Rows("profiles", 25, schema)], 7);

        var preview = await RunAsync<IPreviewGeneratedDataUseCase, Result<GenerationPreviewDto>>(u => u.ExecuteAsync(request, null, Ct));

        Assert.True(preview.IsSuccess, preview.Error?.Message);
        Assert.All(preview.Value.Plan.Tables, t => Assert.Null(t.Blocked));
        Assert.Equal(5, preview.Value.Plan.Tables.Count);
        Assert.Equal(3, preview.Value.Plan.Tables.Count(t => !t.Chosen && t.IncludedBy is not null));
        Assert.Equal(0, await ScalarAsync(connect(), "SELECT COUNT(*) FROM customers"));
        var items = preview.Value.Previews.Single(p => p.Table.EndsWith("order_items", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(GenerationLimits.PreviewRows, items.Rows.Count);

        var report = await GenerateAsync(request);

        Assert.True(report.Applied, Failures(report));
        foreach (var table in report.Plan.Tables)
        {
            Assert.Equal(table.Rows, await ScalarAsync(connect(), "SELECT COUNT(*) FROM " + table.Name));
        }

        Assert.Equal(300, await ScalarAsync(connect(), "SELECT COUNT(*) FROM order_items"));
        foreach (var query in Orphans)
        {
            Assert.Equal(0, await ScalarAsync(connect(), query));
        }

        Assert.Equal(0, await ScalarAsync(connect(), "SELECT COUNT(*) FROM customers WHERE email NOT LIKE '%@example.com'"));

        // A second run only adds: the tables keep what they had and the unique keys go on from there.
        var again = await GenerateAsync(new GenerationRequest(session, [Rows(itemsName, 50, schema)], 8));
        Assert.True(again.Applied, Failures(again));
        Assert.Equal(350, await ScalarAsync(connect(), "SELECT COUNT(*) FROM order_items"));
    }

    private async Task<string> DumpAsync(Func<DbConnection> connect)
    {
        var text = new System.Text.StringBuilder();
        foreach (var query in new[]
        {
            "SELECT * FROM customers ORDER BY id", "SELECT * FROM profiles ORDER BY customer_id", "SELECT * FROM orders ORDER BY id",
            "SELECT * FROM order_items ORDER BY order_id, product_code", "SELECT * FROM products ORDER BY code",
        })
        {
            await using var connection = connect();
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = query;
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    text.Append(Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)).Append('|');
                }

                text.AppendLine();
            }
        }

        return text.ToString();
    }

    private Func<DbConnection> SqliteFile(string file) =>
        () => new SqliteConnection($"Data Source={Path.Combine(_directory, file)};Pooling=False;Foreign Keys=True");

    private static readonly string SqliteGenerationSchema = GenerationSchema("INTEGER PRIMARY KEY", "DATETIME");

    [Fact]
    public async Task Generate_OnSqlite_IncludesEmptyTables_AndTheSameSeedRepeatsTheRows()
    {
        var first = await SqliteAsync("gen-1.db", SqliteGenerationSchema);
        var second = await SqliteAsync("gen-2.db", SqliteGenerationSchema);

        await AssertGenerationAsync(first, SqliteFile("gen-1.db"), "main");
        await AssertGenerationAsync(second, SqliteFile("gen-2.db"), "main");

        Assert.Equal(await DumpAsync(SqliteFile("gen-1.db")), await DumpAsync(SqliteFile("gen-2.db")));
        Assert.Equal(0, await ScalarAsync(SqliteFile("gen-1.db")(), "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    [Fact]
    public async Task Generate_SelfReferencesAndCycles_AreWrittenInRounds_AndAMandatoryCycleIsLeftOut()
    {
        var session = await SqliteAsync("gen-cycle.db", SelfSchema + """
            CREATE TABLE teams (id INTEGER PRIMARY KEY, name TEXT NOT NULL, captain_id INTEGER REFERENCES players (id));
            CREATE TABLE players (id INTEGER PRIMARY KEY, name TEXT NOT NULL, team_id INTEGER NOT NULL REFERENCES teams (id));
            CREATE TABLE roots (id INT NOT NULL PRIMARY KEY, parent_id INTEGER NOT NULL REFERENCES roots (id));
            CREATE TABLE hens (id INTEGER PRIMARY KEY, egg_id INTEGER NOT NULL REFERENCES eggs (id));
            CREATE TABLE eggs (id INTEGER PRIMARY KEY, hen_id INTEGER NOT NULL REFERENCES hens (id));
            """);
        var request = new GenerationRequest(session, [Rows("staff", 40, "main"), Rows("players", 30, "main"), Rows("roots", 10, "main"), Rows("hens", 5, "main")], 3);

        var report = await GenerateAsync(request);

        var connect = SqliteFile("gen-cycle.db");
        Assert.True(report.Results.All(r => r.Status == GenerationStatus.Completed), Failures(report));
        Assert.Equal(40, await ScalarAsync(connect(), "SELECT COUNT(*) FROM staff"));
        Assert.True(await ScalarAsync(connect(), "SELECT COUNT(*) FROM staff WHERE manager_id IS NOT NULL") > 0);
        Assert.True(await ScalarAsync(connect(), "SELECT COUNT(*) FROM teams WHERE captain_id IS NOT NULL") > 0);
        Assert.Equal(10, await ScalarAsync(connect(), "SELECT COUNT(*) FROM roots"));
        Assert.Equal(0, await ScalarAsync(connect(), "SELECT COUNT(*) FROM pragma_foreign_key_check"));
        Assert.All(report.Plan.Tables.Where(t => t.Name is "hens" or "eggs"), t => Assert.NotNull(t.Blocked));
        Assert.Equal(0, await ScalarAsync(connect(), "SELECT COUNT(*) FROM hens"));
    }

    [Fact]
    public async Task Generate_AFailingGroupIsUndone_AndTheIndependentOneStays()
    {
        var session = await SqliteAsync("gen-fail.db", """
            CREATE TABLE a_parent (id INTEGER PRIMARY KEY, name TEXT);
            CREATE TABLE a_child (id INTEGER PRIMARY KEY, parent_id INTEGER NOT NULL REFERENCES a_parent (id), qty INTEGER NOT NULL CHECK (qty < 0), note TEXT);
            CREATE TABLE b_alone (id INTEGER PRIMARY KEY, name TEXT);
            """);
        var request = new GenerationRequest(session, [Rows("a_child", 20, "main"), Rows("b_alone", 15, "main")], 1);

        var report = await GenerateAsync(request);

        var connect = SqliteFile("gen-fail.db");
        Assert.False(report.Applied);
        Assert.Equal(GenerationStatus.Failed, report.Results.Single(r => r.Table == "main.a_child").Status);
        Assert.Equal(0, await ScalarAsync(connect(), "SELECT COUNT(*) FROM a_parent"));
        Assert.Equal(15, await ScalarAsync(connect(), "SELECT COUNT(*) FROM b_alone"));
    }

    [Fact]
    public async Task Generate_Cancelled_UndoesTheGroup_AndReadOnlyWritesNothing()
    {
        var session = await SqliteAsync("gen-cancel.db", "CREATE TABLE t (id INTEGER PRIMARY KEY, name TEXT)");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var progress = new InlineProgress(p =>
        {
            if (p.Completed is > 2_000)
            {
                cancel.Cancel();
            }
        });

        var report = await GenerateAsync(new GenerationRequest(session, [Rows("t", 50_000, "main")], 1), progress, cancel.Token);

        Assert.Equal(GenerationStatus.Failed, Assert.Single(report.Results).Status);
        Assert.Equal(0, await ScalarAsync(SqliteFile("gen-cancel.db")(), "SELECT COUNT(*) FROM t"));

        var created = await RunAsync<ICreateConnectionUseCase, Result<Application.Contracts.Connections.ConnectionProfileDto>>(u => u.ExecuteAsync(
            new("leitura", "sqlite", "Production", "None", Path.Combine(_directory, "gen-cancel.db"), null, null, null, true, false, 30), Ct));
        var readOnly = (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Value.Id, Ct))).Value.SessionId.Value;
        var refused = await RunAsync<IGenerateDataUseCase, Result<GenerationReportDto>>(u => u.ExecuteAsync(
            new GenerationRequest(readOnly, [Rows("t", 5, "main")], 1), null, Ct));
        Assert.Equal("query.read_only_violation", refused.Error?.Code);
    }

    [Fact]
    public async Task Generate_AHundredThousandRows_KeepsMemoryStable()
    {
        var session = await SqliteAsync("gen-large.db", "CREATE TABLE people (id INTEGER PRIMARY KEY, name TEXT, email TEXT UNIQUE, city TEXT, born DATE, score DECIMAL(8,2))");
        var live = new List<long>();
        var progress = new InlineProgress(p =>
        {
            if (p.Stage != "analyze" && p.Completed is { } done && done % 10_000 == 0)
            {
                live.Add(GC.GetTotalMemory(forceFullCollection: true));
            }
        });
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var report = await GenerateAsync(new GenerationRequest(session, [Rows("people", 100_000, "main")], 1), progress);

        Assert.True(report.Applied, Failures(report));
        Assert.Equal(100_000, await ScalarAsync(SqliteFile("gen-large.db")(), "SELECT COUNT(DISTINCT email) FROM people"));
        Assert.True(live.Count >= 5);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"100 thousand rows in {watch.Elapsed.TotalSeconds:F1}s; live heap MiB: {string.Join(' ', live.Select(b => b / 1024 / 1024))}");
        Assert.True(live[^1] - live[0] < 30 * 1024 * 1024, $"Heap grew from {live[0]} to {live[^1]}.");
    }

    [Fact]
    public async Task Generate_OnDuckDb_FillsTheChain()
    {
        var session = await DuckDbAsync("gen.duckdb", GenerationSchema("INTEGER PRIMARY KEY", "TIMESTAMP"));

        await AssertGenerationAsync(session, () => new DuckDBConnection($"Data Source={Path.Combine(_directory, "gen.duckdb")}"), "main");
    }

    [Fact]
    public async Task Generate_OnSqlServer_ReadsTheIdentityKeysBack()
    {
        var admin = TestServers.ConnectionString("MDA_TEST_SQLSERVER", "data generation tests");
        var builder = new SqlConnectionStringBuilder(admin) { Pooling = false, InitialCatalog = "master" };
        Assert.SkipUnless(builder.IntegratedSecurity, "The test opens the connection with integrated security.");
        var database = "mda_gen_" + Guid.NewGuid().ToString("N")[..12];
        DbConnection Connect(string catalog) => new SqlConnection(new SqlConnectionStringBuilder(builder.ConnectionString) { InitialCatalog = catalog }.ConnectionString);

        try
        {
            await SqlAsync(Connect("master"), $"CREATE DATABASE [{database}]");
            await SqlAsync(Connect(database), GenerationSchema("INT IDENTITY(5,3) PRIMARY KEY", "DATETIME2") + SelfSchema
                + "CREATE TABLE kinds (id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, flag BIT, t TINYINT, s SMALLINT, m MONEY, d DATETIMEOFFSET, c CHAR(3), b VARBINARY(8), x TIME)");
            var session = await OpenAsync("sqlserver", "Integrated", builder.DataSource, database);

            await AssertGenerationAsync(session, () => Connect(database), "dbo");
            var more = await GenerateAsync(new GenerationRequest(session, [Rows("staff", 30, "dbo"), Rows("kinds", 1_200, "dbo")], 2));

            Assert.True(more.Applied, Failures(more));
            Assert.Equal(1_200, await ScalarAsync(Connect(database), "SELECT COUNT(*) FROM kinds"));
            Assert.True(await ScalarAsync(Connect(database), "SELECT COUNT(*) FROM staff WHERE manager_id IS NOT NULL") > 0);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await SqlAsync(Connect("master"), $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
        }
    }

    [Theory]
    [InlineData("postgresql", "MDA_TEST_POSTGRES")]
    [InlineData("mysql", "MDA_TEST_MYSQL")]
    [InlineData("mariadb", "MDA_TEST_MARIADB")]
    public async Task Generate_OnAServer_FillsTheTables(string connector, string variable)
    {
        var admin = TestServers.ConnectionString(variable, "data generation tests");
        await UseMemorySecretsAsync();
        var postgres = connector == "postgresql";
        Func<string?, DbConnection> connect = name => postgres
            ? new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin) { Pooling = false, Database = name ?? "postgres" }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(admin) { Pooling = false, Database = name ?? string.Empty }.ConnectionString);
        var npgsql = postgres ? new NpgsqlConnectionStringBuilder(admin) : null;
        var mysql = postgres ? null : new MySqlConnectionStringBuilder(admin);
        var endpoint = postgres ? $"{npgsql!.Host}:{npgsql.Port}" : string.Create(CultureInfo.InvariantCulture, $"{mysql!.Server}:{mysql.Port}");
        var (user, password) = postgres ? (npgsql!.Username!, npgsql.Password!) : (mysql!.UserID, mysql.Password);
        var database = "mda_gen_" + Guid.NewGuid().ToString("N");

        try
        {
            await SqlAsync(connect(null), $"CREATE DATABASE {database}");

            // MySQL ignores a REFERENCES written on the column: the keys go as table constraints.
            var schema = postgres
                ? GenerationSchema("INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY", "TIMESTAMP") + SelfSchema
                : """
                    CREATE TABLE customers (id INTEGER AUTO_INCREMENT PRIMARY KEY, name VARCHAR(60) NOT NULL, email VARCHAR(80) NOT NULL UNIQUE, cpf VARCHAR(14), city VARCHAR(40), born DATE);
                    CREATE TABLE profiles (customer_id INTEGER NOT NULL PRIMARY KEY, nickname VARCHAR(20) NOT NULL UNIQUE, FOREIGN KEY (customer_id) REFERENCES customers (id));
                    CREATE TABLE products (code INTEGER NOT NULL PRIMARY KEY, label VARCHAR(30) NOT NULL, price DECIMAL(10,2) NOT NULL, active INTEGER NOT NULL);
                    CREATE TABLE orders (id INTEGER AUTO_INCREMENT PRIMARY KEY, customer_id INTEGER NOT NULL, placed DATETIME NOT NULL, note VARCHAR(10), FOREIGN KEY (customer_id) REFERENCES customers (id));
                    CREATE TABLE order_items (order_id INTEGER NOT NULL, product_code INTEGER NOT NULL, quantity INTEGER NOT NULL, PRIMARY KEY (order_id, product_code),
                        FOREIGN KEY (order_id) REFERENCES orders (id), FOREIGN KEY (product_code) REFERENCES products (code));
                    CREATE TABLE staff (id INTEGER NOT NULL PRIMARY KEY, name VARCHAR(40) NOT NULL, manager_id INTEGER, FOREIGN KEY (manager_id) REFERENCES staff (id));
                    """;
            await SqlAsync(connect(database), schema);
            var session = await OpenServerAsync(connector, endpoint, database, user, password);

            await AssertGenerationAsync(session, () => connect(database), postgres ? "public" : null);
            var more = await GenerateAsync(new GenerationRequest(session, [Rows("staff", 30, postgres ? "public" : null)], 2));
            Assert.True(more.Applied, Failures(more));
            Assert.True(await ScalarAsync(connect(database), "SELECT COUNT(*) FROM staff WHERE manager_id IS NOT NULL") > 0);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await SqlAsync(connect(null), $"DROP DATABASE IF EXISTS {database}" + (postgres ? " WITH (FORCE)" : string.Empty));
        }
    }

    // Reports on the thread of the work, so that a cancellation reaches it between two batches.
    private sealed class InlineProgress(Action<OperationProgress> report) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => report(value);
    }
}
