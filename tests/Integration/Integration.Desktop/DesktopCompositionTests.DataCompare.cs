using System.Data.Common;
using System.Globalization;
using DuckDB.NET.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.TestSupport;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Comparison and synchronization of data (RF-MDA-045, ADR-MDA-076) between real databases.</summary>
public sealed partial class DesktopCompositionTests
{
    // The same rows written with the types of each database; {0} is the date and time type.
    private static string CompareSchema(string boolean, string moment, string blob) => $"""
        CREATE TABLE items (region VARCHAR(10) NOT NULL, id INTEGER NOT NULL, name VARCHAR(50), price DECIMAL(12,3),
            active {boolean}, born DATE, seen {moment}, code CHAR(5), data {blob}, PRIMARY KEY (region, id));
        CREATE TABLE words (k VARCHAR(20) NOT NULL PRIMARY KEY, v INTEGER);
        """;

    private static string CompareRows(string bytes, string yes, string no) => $"""
        INSERT INTO items VALUES ('north', 1, 'same', 10.500, {yes}, '2026-01-31', '2026-01-31 10:20:30', 'ab', {bytes});
        INSERT INTO items VALUES ('north', 2, 'before', 1.000, {no}, '2026-02-01', NULL, NULL, NULL);
        INSERT INTO items VALUES ('south', 1, NULL, NULL, NULL, NULL, NULL, 'z', NULL);
        INSERT INTO words VALUES ('apple', 1);
        INSERT INTO words VALUES ('Banana', 2);
        INSERT INTO words VALUES ('_under', 3);
        INSERT INTO words VALUES ('éclair', 4);
        INSERT INTO words VALUES ('abc', 5);
        """;

    // What makes the target differ: one row changed, one gone, one more; and a key that only differs in case.
    private const string CompareDrift = """
        UPDATE items SET name = 'after' WHERE region = 'north' AND id = 2;
        DELETE FROM items WHERE region = 'south';
        INSERT INTO items (region, id, name) VALUES ('west', 9, 'extra');
        DELETE FROM words WHERE k = 'abc';
        INSERT INTO words VALUES ('ABC', 5);
        UPDATE words SET v = 30 WHERE k = '_under';
        """;

    private async Task<DataComparisonDto> CompareAsync(Guid source, string sourceTable, Guid target, string targetTable)
    {
        var request = new DataCompareRequest(source, sourceTable, target, targetTable);
        var result = await RunAsync<ICompareTableDataUseCase, Result<DataComparisonDto>>(u => u.CompareAsync(request, null, Ct));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task<SyncDataResultDto> SyncAsync(DataComparisonDto comparison, bool delete)
    {
        var request = new SyncDataRequest(comparison, true, true, delete);
        var asked = await RunAsync<ISyncTableDataUseCase, Result<SyncDataResultDto>>(u => u.ExecuteAsync(request, null, Ct));
        Assert.True(asked.IsSuccess, asked.Error?.Message);
        Assert.Equal(SyncDataStatus.ConfirmationRequired, asked.Value.Status);
        var done = await RunAsync<ISyncTableDataUseCase, Result<SyncDataResultDto>>(u => u.ExecuteAsync(
            request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct));
        Assert.True(done.IsSuccess, done.Error?.Message);
        return done.Value;
    }

    private async Task<string> TableIdAsync(Guid session, string name)
    {
        var tables = await RunAsync<IListTablesUseCase, Result<IReadOnlyList<Application.Contracts.Transfer.TableRefDto>>>(u => u.ExecuteAsync(session, Ct));
        Assert.True(tables.IsSuccess, tables.Error?.Message);
        return tables.Value.Single(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ObjectId;
    }

    private async Task AssertCompareAndSyncAsync(Guid source, Guid target, Func<string, Task> onTarget)
    {
        var items = (Source: await TableIdAsync(source, "items"), Target: await TableIdAsync(target, "items"));
        var words = (Source: await TableIdAsync(source, "words"), Target: await TableIdAsync(target, "words"));

        // Equivalent types of the two databases are not differences.
        var equal = await CompareAsync(source, items.Source, target, items.Target);
        Assert.Equal((3L, 0L, 0L, 0L), (equal.Same, equal.Different, equal.OnlySource, equal.OnlyTarget));
        Assert.All(equal.Columns, c => Assert.True(c.IsComparable, c.Source));

        await onTarget(CompareDrift);
        var found = await CompareAsync(source, items.Source, target, items.Target);
        Assert.Equal((1L, 1L, 1L, 1L), (found.Same, found.Different, found.OnlySource, found.OnlyTarget));
        var rows = await RunAsync<ICompareTableDataUseCase, Result<IReadOnlyList<DifferenceRowDto>>>(u => u.ReadRowsAsync(found, found.Differences, Ct));
        Assert.True(rows.IsSuccess, rows.Error?.Message);
        var changed = rows.Value.Single(r => r.Difference.Kind == DataDifferenceKind.Different);
        Assert.Equal(["name"], found.Columns.Where((_, i) => changed.Changed[i]).Select(c => c.Source));

        // A key that only differs in case is another row, whatever the collation of either side.
        var text = await CompareAsync(source, words.Source, target, words.Target);
        Assert.Equal((3L, 1L, 1L, 1L), (text.Same, text.Different, text.OnlySource, text.OnlyTarget));

        // A row changed after the comparison undoes everything.
        await onTarget("UPDATE items SET name = 'meanwhile' WHERE region = 'north' AND id = 2;");
        var conflict = await SyncAsync(found, delete: true);
        Assert.Equal(SyncDataStatus.Conflict, conflict.Status);
        var untouched = await CompareAsync(source, items.Source, target, items.Target);
        Assert.Equal((1L, 1L, 1L, 1L), (untouched.Same, untouched.Different, untouched.OnlySource, untouched.OnlyTarget));

        var applied = await SyncAsync(untouched, delete: true);
        Assert.True(applied.Status == SyncDataStatus.Applied, applied.Status + " " + applied.Message);
        var after = await CompareAsync(source, items.Source, target, items.Target);
        Assert.Equal((3L, 0L, 0L, 0L), (after.Same, after.Different, after.OnlySource, after.OnlyTarget));

        var appliedText = await SyncAsync(text, delete: true);
        Assert.True(appliedText.Status == SyncDataStatus.Applied, appliedText.Status + " " + appliedText.Message);
        var afterText = await CompareAsync(source, words.Source, target, words.Target);
        Assert.Equal((5L, 0L, 0L, 0L), (afterText.Same, afterText.Different, afterText.OnlySource, afterText.OnlyTarget));
    }

    private async Task<Guid> CompareSourceAsync() =>
        await SqliteAsync("compare-source.db", CompareSchema("BOOLEAN", "DATETIME", "BLOB") + CompareRows("X'00FF10'", "1", "0"));

    private Task SqliteTargetAsync(string file, string sql) =>
        SqlAsync(new SqliteConnection($"Data Source={Path.Combine(_directory, file)};Pooling=False"), sql);

    [Fact]
    public async Task DataCompare_ByAnotherDeclaredKey_PairsTheRowsWithIt()
    {
        const string Table = "CREATE TABLE people (id INTEGER NOT NULL PRIMARY KEY, email TEXT NOT NULL UNIQUE, nick TEXT UNIQUE, name TEXT);";
        var source = await SqliteAsync("key-source.db", Table + "INSERT INTO people VALUES (1, 'a@example.com', 'a', 'Ann');");
        var target = await SqliteAsync("key-target.db", Table + "INSERT INTO people VALUES (7, 'a@example.com', 'a', 'Anne');");
        var request = new DataCompareRequest(source, await TableIdAsync(source, "people"), target, await TableIdAsync(target, "people"));

        // The nullable unique column is not offered.
        var described = await RunAsync<ICompareTableDataUseCase, Result<DataCompareColumnsDto>>(u => u.DescribeAsync(request, Ct));
        Assert.True(described.IsSuccess, described.Error?.Message);
        Assert.Equal(["id", "email"], described.Value.KeyChoices.Select(k => string.Join(",", k)));

        var byEmail = await RunAsync<ICompareTableDataUseCase, Result<DataComparisonDto>>(
            u => u.CompareAsync(request with { KeyColumns = ["email"] }, null, Ct));
        Assert.True(byEmail.IsSuccess, byEmail.Error?.Message);
        Assert.Equal((1L, 0L, 0L), (byEmail.Value.Different, byEmail.Value.OnlySource, byEmail.Value.OnlyTarget));

        var refused = await RunAsync<ICompareTableDataUseCase, Result<DataComparisonDto>>(
            u => u.CompareAsync(request with { KeyColumns = ["name"] }, null, Ct));
        Assert.Equal("compare.key_invalid", refused.Error?.Code);
    }

    [Fact]
    public async Task DataCompare_BetweenSqliteFiles_FindsAndSynchronizes()
    {
        var source = await CompareSourceAsync();
        var target = await SqliteAsync("compare-target.db", CompareSchema("BOOLEAN", "DATETIME", "BLOB") + CompareRows("X'00FF10'", "1", "0"));

        await AssertCompareAndSyncAsync(source, target, sql => SqliteTargetAsync("compare-target.db", sql));
    }

    [Fact]
    public async Task DataCompare_FromSqliteToDuckDb_FindsAndSynchronizes()
    {
        var source = await CompareSourceAsync();
        var target = await DuckDbAsync(
            "compare-target.duckdb", CompareSchema("BOOLEAN", "TIMESTAMP", "BLOB") + CompareRows("'\\x00\\xFF\\x10'::BLOB", "true", "false"));

        await AssertCompareAndSyncAsync(
            source, target, sql => SqlAsync(new DuckDBConnection($"Data Source={Path.Combine(_directory, "compare-target.duckdb")}"), sql));
    }

    [Fact]
    public async Task DataCompare_FromSqliteToSqlServer_FindsAndSynchronizes()
    {
        var admin = TestServers.ConnectionString("MDA_TEST_SQLSERVER", "data comparison tests");
        var builder = new SqlConnectionStringBuilder(admin) { Pooling = false, InitialCatalog = "master" };
        Assert.SkipUnless(builder.IntegratedSecurity, "The test opens the connection with integrated security.");
        var database = "mda_cmp_" + Guid.NewGuid().ToString("N")[..12];
        DbConnection Connect(string catalog) => new SqlConnection(new SqlConnectionStringBuilder(builder.ConnectionString) { InitialCatalog = catalog }.ConnectionString);

        try
        {
            await SqlAsync(Connect("master"), $"CREATE DATABASE [{database}]");
            await SqlAsync(Connect(database), CompareSchema("BIT", "DATETIME2", "VARBINARY(20)") + CompareRows("0x00FF10", "1", "0"));
            var source = await CompareSourceAsync();
            var target = await OpenAsync("sqlserver", "Integrated", builder.DataSource, database);

            await AssertCompareAndSyncAsync(source, target, sql => SqlAsync(Connect(database), sql));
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
    public async Task DataCompare_FromSqliteToAServer_FindsAndSynchronizes(string connector, string variable)
    {
        var admin = TestServers.ConnectionString(variable, "data comparison tests");
        await UseMemorySecretsAsync();
        var postgres = connector == "postgresql";
        Func<string?, DbConnection> connect = name => postgres
            ? new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin) { Pooling = false, Database = name ?? "postgres" }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(admin) { Pooling = false, Database = name ?? string.Empty }.ConnectionString);
        var npgsql = postgres ? new NpgsqlConnectionStringBuilder(admin) : null;
        var mysql = postgres ? null : new MySqlConnectionStringBuilder(admin);
        var endpoint = postgres ? $"{npgsql!.Host}:{npgsql.Port}" : string.Create(CultureInfo.InvariantCulture, $"{mysql!.Server}:{mysql.Port}");
        var (user, password) = postgres ? (npgsql!.Username!, npgsql.Password!) : (mysql!.UserID, mysql.Password);
        var database = "mda_cmp_" + Guid.NewGuid().ToString("N");

        try
        {
            await SqlAsync(connect(null), $"CREATE DATABASE {database}");
            var schema = postgres ? CompareSchema("BOOLEAN", "TIMESTAMP", "BYTEA") : CompareSchema("BOOLEAN", "DATETIME", "VARBINARY(20)");
            var rows = postgres ? CompareRows("'\\x00FF10'::bytea", "true", "false") : CompareRows("X'00FF10'", "1", "0");

            // The default collation of MySQL takes 'abc' and 'ABC' as the same key; the test needs them apart.
            await SqlAsync(connect(database), schema.Replace("k VARCHAR(20)", postgres ? "k VARCHAR(20)" : "k VARCHAR(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", StringComparison.Ordinal) + rows);
            var source = await CompareSourceAsync();
            var target = await OpenServerAsync(connector, endpoint, database, user, password);

            await AssertCompareAndSyncAsync(source, target, sql => SqlAsync(connect(database), sql));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await SqlAsync(connect(null), $"DROP DATABASE IF EXISTS {database}" + (postgres ? " WITH (FORCE)" : string.Empty));
        }
    }

    [Fact]
    public async Task DataCompare_WithoutAKey_IsRefused_AndAReadOnlyTargetIsNotWritten()
    {
        var source = await SqliteAsync("nokey.db", "CREATE TABLE t (a INTEGER, b TEXT); CREATE TABLE u (id INTEGER PRIMARY KEY); INSERT INTO u VALUES (1);");
        var table = await TableIdAsync(source, "t");
        var keyed = await TableIdAsync(source, "u");
        await SqliteTargetAsync("nokey-target.db", "CREATE TABLE u (id INTEGER PRIMARY KEY)");
        var created = await RunAsync<ICreateConnectionUseCase, Result<Application.Contracts.Connections.ConnectionProfileDto>>(u => u.ExecuteAsync(
            new("readonly", "sqlite", "Local", "None", Path.Combine(_directory, "nokey-target.db"), null, null, null, true, false, 30), Ct));
        var readOnly = (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Value.Id, Ct))).Value.SessionId.Value;

        var refused = await RunAsync<ICompareTableDataUseCase, Result<DataComparisonDto>>(u =>
            u.CompareAsync(new DataCompareRequest(source, table, source, keyed), null, Ct));
        var comparison = await CompareAsync(source, keyed, readOnly, await TableIdAsync(readOnly, "u"));
        var blocked = await RunAsync<ISyncTableDataUseCase, Result<SyncDataResultDto>>(u => u.ExecuteAsync(new SyncDataRequest(comparison, true, true), null, Ct));

        Assert.True(refused.IsFailure);
        Assert.Equal(1, comparison.OnlySource);
        Assert.Equal("query.read_only_violation", blocked.Error?.Code);
        Assert.Equal(0, await CountSqliteAsync("nokey-target.db", "SELECT COUNT(*) FROM u"));
    }
}
