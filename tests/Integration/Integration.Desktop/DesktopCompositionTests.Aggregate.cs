using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.TestSupport;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Grouping and calculations (ADR-MDA-075): what the server answers matches what is worked out from the rows.</summary>
public sealed partial class DesktopCompositionTests
{
    private static readonly string[] SalesSchema =
    [
        "CREATE TABLE sales (id INTEGER PRIMARY KEY, region VARCHAR(20), qty INTEGER, price DECIMAL(12,3), ratio DOUBLE PRECISION, sold DATE, big BIGINT)",
        "INSERT INTO sales VALUES (1, 'north', 2000000000, 10.125, 0.1, '2026-01-05', 9223372036854775000)",
        "INSERT INTO sales VALUES (2, 'north', 2000000000, 0.005, 0.2, '2026-02-01', 9223372036854775000)",
        "INSERT INTO sales VALUES (3, 'south', 1, NULL, NULL, NULL, 1)",
        "INSERT INTO sales VALUES (4, 'south', 2, 5.000, 0.5, '2025-12-31', 2)",
        "INSERT INTO sales VALUES (5, NULL, NULL, 7.500, 1.5, '2026-03-03', NULL)",
        "INSERT INTO sales VALUES (6, 'south', 2, 5.000, 0.25, '2025-12-31', 2)",
    ];

    private static string Canonical(object? value) => value switch
    {
        null => "null",
        float or double or decimal or int or long or short or byte =>
            Math.Round(Convert.ToDecimal(value, CultureInfo.InvariantCulture), 5).ToString("0.#####", CultureInfo.InvariantCulture),
        System.Numerics.BigInteger big => big.ToString(CultureInfo.InvariantCulture),
        DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };

    private static List<string> Lines(AggregateResult result) =>
        [.. result.Rows.Select(r => string.Join(" | ", r.Select(Canonical))).Order(StringComparer.Ordinal)];

    private Task<Result<AggregateResult>> TableAggregateAsync(Guid session, string table, AggregateSpec spec, params BrowseFilterDto[] filters) =>
        RunAsync<IAggregateDataUseCase, Result<AggregateResult>>(u => u.AggregateTableAsync(new TableAggregateRequest(session, table, filters, spec), Ct));

    private Task<Result<AggregateResult>> QueryAggregateAsync(Guid session, string sql, AggregateSpec spec) =>
        RunAsync<IAggregateDataUseCase, Result<AggregateResult>>(u => u.AggregateQueryAsync(new QueryAggregateRequest(session, sql, spec), null, Ct));

    private async Task AssertAggregatesAsync(Guid session)
    {
        var plan = await RunAsync<ISearchDataUseCase, Result<DataSearchPlanDto>>(u => u.PlanAsync(session, Ct));
        Assert.True(plan.IsSuccess, plan.Error?.Message);
        var table = plan.Value.Tables.Single(t => t.Name.Equals("sales", StringComparison.OrdinalIgnoreCase));
        var name = table.Schema is null ? table.Name : table.Schema + "." + table.Name;
        AggregateMeasure[] measures =
        [
            .. new[] { "qty", "price", "ratio" }.SelectMany(c => new[]
            {
                AggregateFunction.Count, AggregateFunction.Distinct, AggregateFunction.Nulls, AggregateFunction.Sum,
                AggregateFunction.Average, AggregateFunction.Min, AggregateFunction.Max,
            }.Select(f => new AggregateMeasure(c, f))).Take(20),
        ];

        foreach (var spec in new AggregateSpec[]
        {
            new([], measures),
            new(["region"], measures),
            new(["region", "qty"], [new("sold", AggregateFunction.Max), new("region", AggregateFunction.Min), new("sold", AggregateFunction.Nulls)]),
            new(["region"], []),
        })
        {
            var server = await TableAggregateAsync(session, table.ObjectId, spec);
            Assert.True(server.IsSuccess, server.Error?.Message);
            var local = await QueryAggregateAsync(session, "SELECT * FROM " + name, spec);
            Assert.True(local.IsSuccess, local.Error?.Message);
            Assert.Equal(Lines(local.Value), Lines(server.Value));
            Assert.Equal(local.Value.SourceRows, server.Value.SourceRows);
        }

        // The filters of the grid restrict what is calculated.
        var filtered = await TableAggregateAsync(session, table.ObjectId, new(["region"], [new("qty", AggregateFunction.Sum)]), new BrowseFilterDto("id", BrowseOperator.LessOrEqual, "2"));
        Assert.True(filtered.IsSuccess, filtered.Error?.Message);
        Assert.Equal(["north | 2 | 4000000000"], Lines(filtered.Value));

        // A sum past the type of the column is exact or refused, never wrong.
        var overflow = await TableAggregateAsync(session, table.ObjectId, new([], [new("big", AggregateFunction.Sum)]));
        if (overflow.IsSuccess)
        {
            Assert.Equal("18446744073709550005", Canonical(overflow.Value.Rows[0][1]));
        }

        var wrongKind = await TableAggregateAsync(session, table.ObjectId, new([], [new("region", AggregateFunction.Sum)]));
        Assert.Equal("aggregate.column_kind", wrongKind.Error?.Code);
        Assert.Equal("aggregate.requires_single_read", (await QueryAggregateAsync(session, "DELETE FROM " + name, new([], []))).Error?.Code);
        Assert.Equal("aggregate.requires_single_read", (await QueryAggregateAsync(session, "SELECT 1; SELECT 2", new([], []))).Error?.Code);
    }

    private static async Task SqlEachSalesAsync(Func<DbConnection> connect)
    {
        foreach (var statement in SalesSchema)
        {
            await SqlAsync(connect(), statement);
        }
    }

    [Fact]
    public async Task Aggregates_InSqlite() => await AssertAggregatesAsync(await SqliteAsync("sales.db", string.Join(';', SalesSchema)));

    [Fact]
    public async Task Aggregates_InDuckDb() => await AssertAggregatesAsync(await DuckDbAsync("sales.duckdb", string.Join(';', SalesSchema)));

    [Fact]
    public async Task Aggregates_InSqlServerLocalDb()
    {
        var server = Environment.GetEnvironmentVariable("MDA_TEST_SQLSERVER");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(server) || !server.Contains("(localdb)", StringComparison.OrdinalIgnoreCase), "MDA_TEST_SQLSERVER is not a LocalDB.");
        var name = "mda_aggregate_" + Guid.NewGuid().ToString("N");
        DbConnection Connect(string? database) => new SqlConnection(
            new SqlConnectionStringBuilder(server) { Pooling = false, InitialCatalog = database ?? "master" }.ConnectionString);
        try
        {
            await SqlAsync(Connect(null), $"CREATE DATABASE {name}");
            await SqlEachSalesAsync(() => Connect(name));
            await AssertAggregatesAsync(await OpenAsync("sqlserver", "Integrated", @"(localdb)\MSSQLLocalDB", name));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await SqlAsync(Connect(null), $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {name} END");
        }
    }

    [Theory]
    [InlineData("postgresql", "MDA_TEST_POSTGRES")]
    [InlineData("mysql", "MDA_TEST_MYSQL")]
    [InlineData("mariadb", "MDA_TEST_MARIADB")]
    public async Task Aggregates_InAServer(string connector, string variable)
    {
        var admin = TestServers.ConnectionString(variable, "aggregation tests");
        await UseMemorySecretsAsync();
        var postgres = connector == "postgresql";
        Func<string?, DbConnection> connect = database => postgres
            ? new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? "postgres" }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? string.Empty }.ConnectionString);
        var npgsql = postgres ? new NpgsqlConnectionStringBuilder(admin) : null;
        var mysql = postgres ? null : new MySqlConnectionStringBuilder(admin);
        var endpoint = postgres ? $"{npgsql!.Host}:{npgsql.Port}" : $"{mysql!.Server}:{mysql.Port}";
        var (user, password) = postgres ? (npgsql!.Username!, npgsql.Password!) : (mysql!.UserID, mysql.Password);
        var name = "mda_aggregate_" + Guid.NewGuid().ToString("N");

        try
        {
            await SqlAsync(connect(null), $"CREATE DATABASE {name}");
            await SqlEachSalesAsync(() => connect(name));
            await AssertAggregatesAsync(await OpenServerAsync(connector, endpoint, name, user, password));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await SqlAsync(connect(null), $"DROP DATABASE IF EXISTS {name}" + (postgres ? " WITH (FORCE)" : string.Empty));
        }
    }
}
