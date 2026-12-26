using System.Data.Common;
using DuckDB.NET.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The batch transfer (ADR-MDA-073) against real databases.</summary>
public sealed partial class DesktopCompositionTests
{
    // A parent and a child, a cycle of two tables, a self reference and a check.
    private const string BatchSchema = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, email VARCHAR(100) NOT NULL UNIQUE, age INTEGER CHECK (age > 0));
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers (id), note VARCHAR(50));
        CREATE INDEX orders_customer ON orders (customer_id);
        CREATE TABLE node (id INTEGER PRIMARY KEY, parent INTEGER REFERENCES node (id));
        """;

    private const string BatchCycle = """
        CREATE TABLE egg (id INTEGER PRIMARY KEY, hen_id INTEGER REFERENCES hen (id));
        CREATE TABLE hen (id INTEGER PRIMARY KEY, egg_id INTEGER REFERENCES egg (id));
        """;

    private const string BatchRows = """
        INSERT INTO customers VALUES (1, 'a@x', 30), (2, 'b@x', 40);
        INSERT INTO orders VALUES (10, 1, 'first'), (11, 2, NULL), (12, 2, 'third');
        INSERT INTO node VALUES (1, NULL), (2, 1);
        """;

    private const string CycleRows = """
        INSERT INTO hen VALUES (1, NULL);
        INSERT INTO egg VALUES (1, 1);
        UPDATE hen SET egg_id = 1 WHERE id = 1;
        """;

    private static async Task SqlAsync(DbConnection connection, string sql)
    {
        await using (connection)
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(Ct);
        }
    }

    private async Task<Guid> OpenAsync(string connector, string authentication, string host, string? database)
    {
        var created = await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
            new CreateConnectionRequest(Guid.NewGuid().ToString("N"), connector, "Local", authentication, host, database, null, null, false, false, 30), Ct));
        Assert.True(created.IsSuccess, created.Error?.Message);
        var opened = await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Value.Id, Ct));
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        return opened.Value.SessionId.Value;
    }

    private async Task<Guid> SqliteAsync(string file, string sql)
    {
        var path = Path.Combine(_directory, file);
        await SqlAsync(new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=False"), sql.Length == 0 ? "PRAGMA user_version = 1" : sql);
        return await OpenAsync("sqlite", "None", path, null);
    }

    private async Task<Guid> DuckDbAsync(string file, string sql)
    {
        var path = Path.Combine(_directory, file);
        await SqlAsync(new DuckDBConnection($"Data Source={path}"), sql.Length == 0 ? "SELECT 1" : sql);
        return await OpenAsync("duckdb", "None", path, null);
    }

    private async Task<(BatchTransferReportDto Asked, BatchTransferReportDto Done)> BatchAsync(Guid source, Guid target, params string[] tables)
    {
        var request = new BatchTransferRequest(source, target, [.. tables.Select(t => new BatchTableChoice(null, t))]);
        var asked = await RunAsync<IBatchTransferUseCase, Result<BatchTransferReportDto>>(u => u.ExecuteAsync(request, null, Ct));
        Assert.True(asked.IsSuccess, asked.Error?.Message);
        Assert.True(asked.Value.Confirmation is not null, string.Join(" | ", asked.Value.Blocked.Select(b => b.Key + " " + b.Blocked).Concat(asked.Value.Solutions.Select(s => s.Message))));
        var done = await RunAsync<IBatchTransferUseCase, Result<BatchTransferReportDto>>(u => u.ExecuteAsync(
            request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct));
        Assert.True(done.IsSuccess, done.Error?.Message);
        return (asked.Value, done.Value);
    }

    private static string Failures(BatchTransferReportDto report) =>
        string.Join(" | ", report.Units.Where(u => u.Status != BatchUnitStatus.Completed).Select(u => $"{string.Join(",", u.Tables)}: {u.ErrorCode} {u.Message}")
            .Concat(report.Blocked.Select(b => $"{b.Key}: {b.Blocked}"))
            .Concat(report.Solutions.Select(s => $"{s.Table} {s.Code} {s.Object}")));

    private async Task<long> CountSqliteAsync(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(_directory, file)};Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task BatchTransfer_BetweenSqliteFiles_CreatesTablesKeysAndCycles()
    {
        var source = await SqliteAsync("from.db", BatchSchema + BatchCycle + BatchRows + CycleRows);
        var target = await SqliteAsync("to.db", string.Empty);

        // Only the children are chosen: what they need comes along.
        var (asked, done) = await BatchAsync(source, target, "orders", "node", "egg");

        Assert.Contains(asked.Tables, t => t.Table.Source.Name == "customers" && t.Table.IncludedBy == "orders");
        Assert.True(done.Applied, Failures(done));
        Assert.Equal(9, done.Units.Sum(u => u.RowsCopied));
        Assert.Equal(1, done.Units.Count(u => u.Tables.Count == 2));
        Assert.Equal(1, await CountSqliteAsync("to.db", "SELECT COUNT(*) FROM pragma_foreign_key_list('orders')"));
        Assert.Equal(0, await CountSqliteAsync("to.db", "SELECT COUNT(*) FROM pragma_foreign_key_check"));
        Assert.Equal(1, await CountSqliteAsync("to.db", "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND tbl_name = 'orders' AND sql IS NOT NULL"));
    }

    [Fact]
    public async Task BatchTransfer_InsideOneSqliteDatabase_CopiesWithOtherNames()
    {
        var source = await SqliteAsync("same.db", BatchSchema + BatchRows);
        var target = await OpenAsync("sqlite", "None", Path.Combine(_directory, "same.db"), null);

        var (_, done) = await BatchAsync(source, target, "customers", "orders");

        // Two connections to one file are two connections: the tables exist and have rows, so copies are created beside them.
        Assert.True(done.Applied, Failures(done));
        Assert.Equal(3, await CountSqliteAsync("same.db", "SELECT COUNT(*) FROM orders_2"));
        Assert.Equal(3, await CountSqliteAsync("same.db", "SELECT COUNT(*) FROM orders"));
    }

    [Fact]
    public async Task BatchTransfer_AUnitThatFails_IsUndone_AndWhatNeedsItDoesNotStart()
    {
        // The row without a parent keeps the key out; the row SQLite accepted with a text id is refused by nothing but the check.
        var source = await SqliteAsync("bad.db", """
            PRAGMA ignore_check_constraints = ON;
            CREATE TABLE customers (id INTEGER PRIMARY KEY, age INTEGER CHECK (age > 0));
            CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers (id));
            CREATE TABLE free (id INTEGER PRIMARY KEY);
            INSERT INTO customers VALUES (1, -5);
            INSERT INTO orders VALUES (1, 1);
            INSERT INTO free VALUES (1);
            """);
        var target = await DuckDbAsync("strict.duckdb", "CREATE TABLE customers (id BIGINT PRIMARY KEY, age BIGINT CHECK (age > 0));");

        var (_, done) = await BatchAsync(source, target, "customers", "orders", "free");

        Assert.False(done.Applied);
        Assert.Equal(BatchUnitStatus.Failed, done.Units.Single(u => u.Tables.Single().EndsWith("customers", StringComparison.Ordinal)).Status);
        var orders = done.Units.Single(u => u.Tables.Single().EndsWith("orders", StringComparison.Ordinal));
        Assert.Equal(BatchUnitStatus.NotStarted, orders.Status);
        Assert.NotNull(orders.DependsOn);
        Assert.Equal(BatchUnitStatus.Completed, done.Units.Single(u => u.Tables.Single().EndsWith("free", StringComparison.Ordinal)).Status);
    }

    [Fact]
    public async Task BatchTransfer_ToDuckDb_AndBack_KeepsRows()
    {
        var source = await SqliteAsync("to-duck.db", BatchSchema + BatchCycle + BatchRows + CycleRows);
        var duck = await DuckDbAsync("middle.duckdb", string.Empty);

        var (_, there) = await BatchAsync(source, duck, "orders", "node", "egg", "hen");
        Assert.True(there.Applied, Failures(there));
        Assert.Equal(9, there.Units.Sum(u => u.RowsCopied));

        var back = await SqliteAsync("back.db", string.Empty);
        var (_, returned) = await BatchAsync(duck, back, "orders", "node", "egg", "hen");
        Assert.True(returned.Applied, Failures(returned));
        Assert.Equal(3, await CountSqliteAsync("back.db", "SELECT COUNT(*) FROM orders"));

        var copy = await DuckDbAsync("copy.duckdb", string.Empty);
        var (_, again) = await BatchAsync(duck, copy, "orders", "node", "egg", "hen");
        Assert.True(again.Applied, Failures(again));
    }

    [Fact]
    public async Task BatchTransfer_ToSqlServer_AndBetweenSqlServerDatabases()
    {
        var server = Environment.GetEnvironmentVariable("MDA_TEST_SQLSERVER");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(server) || !server.Contains("(localdb)", StringComparison.OrdinalIgnoreCase), "MDA_TEST_SQLSERVER is not a LocalDB.");
        var names = new[] { "mda_batch_" + Guid.NewGuid().ToString("N"), "mda_batch_" + Guid.NewGuid().ToString("N") };
        Task RunSqlAsync(string database, string sql) => SqlAsync(new SqlConnection($"{server};Initial Catalog={database};Pooling=False"), sql);

        try
        {
            foreach (var name in names)
            {
                await RunSqlAsync("master", $"CREATE DATABASE [{name}]");
            }

            var source = await SqliteAsync("for-server.db", """
                CREATE TABLE customers (id INTEGER PRIMARY KEY, email TEXT NOT NULL UNIQUE, code TEXT, age INTEGER CHECK (age > 0), extra TEXT);
                CREATE TABLE orders (id INTEGER PRIMARY KEY, customer TEXT REFERENCES customers (email), at TEXT);
                CREATE UNIQUE INDEX customers_code ON customers (code);
                INSERT INTO customers VALUES (1, 'a@x', 'abc', 30, NULL), (2, 'A@x', NULL, 40, NULL), (3, 'c@x', NULL, 50, 'x');
                INSERT INTO orders VALUES (1, 'a@x', 'now'), (2, 'A@x', NULL), (3, 'nobody', NULL);
                """);
            var first = await OpenAsync("sqlserver", "Integrated", @"(localdb)\MSSQLLocalDB", names[0]);

            var (_, done) = await BatchAsync(source, first, "orders");

            Assert.True(done.Applied, Failures(done));
            Assert.Equal(6, done.Units.Sum(u => u.RowsCopied));
            Assert.Contains(done.Solutions, s => s.Code == "unique.case_sensitive");
            Assert.Contains(done.Solutions, s => s.Code == "fk.not_validated");

            var second = await OpenAsync("sqlserver", "Integrated", @"(localdb)\MSSQLLocalDB", names[1]);
            var (_, copied) = await BatchAsync(first, second, "orders", "customers");
            Assert.True(copied.Applied, Failures(copied));
            Assert.Equal(6, copied.Units.Sum(u => u.RowsCopied));

            var back = await SqliteAsync("from-server.db", string.Empty);
            var (_, returned) = await BatchAsync(second, back, "customers");
            Assert.True(returned.Applied, Failures(returned));
            Assert.Equal(3, await CountSqliteAsync("from-server.db", "SELECT COUNT(*) FROM customers"));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            foreach (var name in names)
            {
                await RunSqlAsync("master", $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
            }
        }
    }
}
