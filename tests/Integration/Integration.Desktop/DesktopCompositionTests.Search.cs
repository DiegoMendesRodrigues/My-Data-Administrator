using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.TestSupport;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The search of the whole database (ADR-MDA-074) against real databases.</summary>
public sealed partial class DesktopCompositionTests
{
    private static readonly string[] SearchSchema =
    [
        "CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR(100), note VARCHAR(200), age INTEGER)",
        "INSERT INTO people VALUES (1, 'Alice needle', '100% sure', 42), (2, 'Bob', 'under_score [x]', 7), (3, 'Carol', '1000 sure underXscore x', 1)",
        "CREATE TABLE needle_table (needle_column VARCHAR(10))",
        "CREATE VIEW needle_view AS SELECT id FROM people",
        "CREATE INDEX needle_index ON people (name)",
    ];

    private static async Task SqlEachAsync(Func<DbConnection> connect)
    {
        foreach (var statement in SearchSchema)
        {
            await SqlAsync(connect(), statement);
        }
    }

    private Task<Result<ObjectSearchDto>> SearchObjectsAsync(Guid session, string term, bool definitions = false) =>
        RunAsync<ISearchObjectsUseCase, Result<ObjectSearchDto>>(u => u.ExecuteAsync(
            new ObjectSearchRequest(session, term, Enum.GetValues<FoundObjectKind>().ToHashSet(), definitions), Ct));

    private async Task<DataSearchDto> SearchDataAsync(Guid session, string term, bool numbers = false)
    {
        var plan = await RunAsync<ISearchDataUseCase, Result<DataSearchPlanDto>>(u => u.PlanAsync(session, Ct));
        Assert.True(plan.IsSuccess, plan.Error?.Message);
        var result = await RunAsync<ISearchDataUseCase, Result<DataSearchDto>>(u => u.ExecuteAsync(
            new DataSearchRequest(session, term, plan.Value.Tables, Numbers: numbers), null, null, Ct));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private static string LeftOut(IEnumerable<NotSearchedDto> items) => string.Join(" | ", items.Select(i => $"{i.Name} {i.Reason} {i.Detail}"));

    private async Task AssertSearchAsync(Guid session)
    {
        var objects = await SearchObjectsAsync(session, "NEEDLE");
        Assert.True(objects.IsSuccess, objects.Error?.Message);
        Assert.True(objects.Value.IsComplete, LeftOut(objects.Value.NotSearched));
        var found = objects.Value.Objects.Select(o => (o.Kind, Name: o.Name.ToLowerInvariant())).ToList();
        Assert.Contains((FoundObjectKind.Table, "needle_table"), found);
        Assert.Contains((FoundObjectKind.Column, "needle_column"), found);
        Assert.Contains((FoundObjectKind.View, "needle_view"), found);
        Assert.Contains((FoundObjectKind.Index, "needle_index"), found);

        // The text of the definitions only when asked: the view reads "people" and nothing in its name says so.
        var byName = await SearchObjectsAsync(session, "people");
        Assert.DoesNotContain(byName.Value.Objects, o => o.Kind == FoundObjectKind.View);
        var byDefinition = await SearchObjectsAsync(session, "people", definitions: true);
        Assert.True(byDefinition.Value.IsComplete, LeftOut(byDefinition.Value.NotSearched));
        Assert.Contains(byDefinition.Value.Objects, o => o.Kind == FoundObjectKind.View && o.InDefinition);

        var data = await SearchDataAsync(session, "needle");
        Assert.True(data.IsComplete, LeftOut(data.NotSearched));
        var finding = Assert.Single(data.Findings);
        Assert.Equal(("people", "name"), (finding.Table.Name.ToLowerInvariant(), finding.Column.ToLowerInvariant()));
        Assert.Contains("1", finding.Key, StringComparison.Ordinal);
        Assert.Contains("needle", finding.Snippet, StringComparison.OrdinalIgnoreCase);

        // Case is ignored, and the finding keeps the text as the row writes it (ADR-MDA-083).
        var upper = Assert.Single((await SearchDataAsync(session, "NEEDLE")).Findings);
        Assert.Equal(("name", "needle"), (upper.Column.ToLowerInvariant(), upper.Matched));
        Assert.Equal("Alice", Assert.Single((await SearchDataAsync(session, "alice")).Findings).Matched);

        // The wildcards of LIKE are plain characters.
        foreach (var term in new[] { "100%", "r_s", "[x]" })
        {
            var literal = await SearchDataAsync(session, term);
            Assert.True(literal.IsComplete, LeftOut(literal.NotSearched));
            Assert.Equal("note", Assert.Single(literal.Findings).Column.ToLowerInvariant());
        }

        // Numbers only when asked.
        Assert.Empty((await SearchDataAsync(session, "42")).Findings);
        Assert.Equal("age", Assert.Single((await SearchDataAsync(session, "42", numbers: true)).Findings).Column.ToLowerInvariant());

        // Cancelling keeps what was found and says the result is partial.
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var plan = await RunAsync<ISearchDataUseCase, Result<DataSearchPlanDto>>(u => u.PlanAsync(session, Ct));
        var tables = plan.Value.Tables.OrderByDescending(t => t.Name.Equals("people", StringComparison.OrdinalIgnoreCase)).ToList();
        var cancelled = await RunAsync<ISearchDataUseCase, Result<DataSearchDto>>(u => u.ExecuteAsync(
            new DataSearchRequest(session, "needle", tables), null, new Immediate(_ => cancel.Cancel()), cancel.Token));
        Assert.True(cancelled.IsSuccess, cancelled.Error?.Message);
        Assert.True(cancelled.Value.Cancelled);
        Assert.False(cancelled.Value.IsComplete);
        Assert.Single(cancelled.Value.Findings);
        Assert.Contains(cancelled.Value.NotSearched, n => n.Reason == NotSearchedReason.Cancelled);
    }

    private sealed class Immediate(Action<IReadOnlyList<DataFindingDto>> report) : IProgress<IReadOnlyList<DataFindingDto>>
    {
        public void Report(IReadOnlyList<DataFindingDto> value) => report(value);
    }

    [Fact]
    public async Task Search_InSqliteAndDuckDb()
    {
        var sqlite = await SqliteAsync("search.db", string.Join(';', SearchSchema));
        await AssertSearchAsync(sqlite);

        // Past the limit of a table the result is cut, and says so.
        var rows = string.Join(", ", Enumerable.Range(1, SearchLimits.MaxPerTable + 20).Select(i => $"({i}, 'needle {i}')"));
        var full = await SearchDataAsync(await SqliteAsync("full.db", "CREATE TABLE full_t (id INTEGER PRIMARY KEY, name TEXT); INSERT INTO full_t VALUES " + rows), "needle");
        Assert.Equal(SearchLimits.MaxPerTable, full.Findings.Count);
        Assert.False(full.IsComplete);
        Assert.Equal(NotSearchedReason.Cut, Assert.Single(full.NotSearched).Reason);

        var duck = await DuckDbAsync("search.duckdb", string.Join(';', SearchSchema));
        await AssertSearchAsync(duck);
    }

    [Fact]
    public async Task Search_InSqlServerLocalDb()
    {
        var server = Environment.GetEnvironmentVariable("MDA_TEST_SQLSERVER");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(server) || !server.Contains("(localdb)", StringComparison.OrdinalIgnoreCase), "MDA_TEST_SQLSERVER is not a LocalDB.");
        var name = "mda_search_" + Guid.NewGuid().ToString("N");
        DbConnection Connect(string? database) => new SqlConnection(
            new SqlConnectionStringBuilder(server) { Pooling = false, InitialCatalog = database ?? "master" }.ConnectionString);
        try
        {
            await SqlAsync(Connect(null), $"CREATE DATABASE {name}");
            await SqlEachAsync(() => Connect(name));
            await AssertSearchAsync(await OpenAsync("sqlserver", "Integrated", @"(localdb)\MSSQLLocalDB", name));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await SqlAsync(Connect(null), $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {name} END");
        }
    }

    [Theory]
    [InlineData("sqlserver", "MDA_TEST_SQLSERVER")]
    [InlineData("postgresql", "MDA_TEST_POSTGRES")]
    [InlineData("mysql", "MDA_TEST_MYSQL")]
    [InlineData("mariadb", "MDA_TEST_MARIADB")]
    public async Task Search_InAServer(string connector, string variable)
    {
        var admin = TestServers.ConnectionString(variable, "search tests");

        // LocalDB has its own test above, with Windows authentication.
        Assert.SkipWhen(admin.Contains("(localdb)", StringComparison.OrdinalIgnoreCase), "Covered by the LocalDB test.");
        await UseMemorySecretsAsync();
        var name = "mda_search_" + Guid.NewGuid().ToString("N");
        Func<string?, DbConnection> connect;
        string endpoint, user, password;
        if (connector == "postgresql")
        {
            var builder = new NpgsqlConnectionStringBuilder(admin);
            connect = database => new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? "postgres" }.ConnectionString);
            (endpoint, user, password) = ($"{builder.Host}:{builder.Port}", builder.Username!, builder.Password!);
        }
        else if (connector == "sqlserver")
        {
            var builder = new SqlConnectionStringBuilder(admin);
            connect = database => new SqlConnection(new SqlConnectionStringBuilder(admin) { Pooling = false, InitialCatalog = database ?? "master" }.ConnectionString);
            (endpoint, user, password) = (builder.DataSource, builder.UserID, builder.Password);
        }
        else
        {
            var builder = new MySqlConnectionStringBuilder(admin);
            connect = database => new MySqlConnection(new MySqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? string.Empty }.ConnectionString);
            (endpoint, user, password) = ($"{builder.Server}:{builder.Port}", builder.UserID, builder.Password);
        }

        // Only PostgreSQL lists a table the user cannot read: the search has to say so.
        var restricted = connector == "postgresql" ? "mda_r_" + Guid.NewGuid().ToString("N") : null;
        try
        {
            await SqlAsync(connect(null), $"CREATE DATABASE {name}");
            await SqlEachAsync(() => connect(name));
            await AssertSearchAsync(await OpenServerAsync(connector, endpoint, name, user, password));

            if (restricted is not null)
            {
                await SqlAsync(connect(name), $"CREATE ROLE {restricted} LOGIN PASSWORD 'Mda-test-1'; GRANT SELECT ON people TO {restricted}");
                var limited = await OpenServerAsync(connector, endpoint, name, restricted, "Mda-test-1");
                var result = await SearchDataAsync(limited, "needle");
                Assert.False(result.IsComplete);
                Assert.Single(result.Findings);
                Assert.Contains(result.NotSearched, n => n.Name.EndsWith("needle_table", StringComparison.Ordinal) && n.Reason == NotSearchedReason.Failed);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            SqlConnection.ClearAllPools();
            var drop = connector == "sqlserver"
                ? $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {name} END"
                : $"DROP DATABASE IF EXISTS {name}" + (connector == "postgresql" ? " WITH (FORCE)" : string.Empty);
            await SqlAsync(connect(null), drop);
            if (restricted is not null)
            {
                await SqlAsync(connect(null), $"DROP ROLE IF EXISTS {restricted}");
            }
        }
    }

    [Fact]
    public void Search_EveryGeneratedCommandIsARead()
    {
        var registry = _host.Services.GetRequiredService<IConnectorRegistry>();
        var classifier = _host.Services.GetRequiredService<IStatementClassifier>();
        var query = new ObjectSearchQuery("it's 100% [x]", Enum.GetValues<FoundObjectKind>().ToHashSet(), Definitions: true);
        var checkedConnectors = 0;
        foreach (var descriptor in registry.GetAll())
        {
            Assert.True(registry.TryGet(new Domain.Common.ConnectorId(descriptor.Id), out var connector));
            if (connector!.ObjectSearch is not { } search)
            {
                continue;
            }

            var commands = search.BuildSteps(query).Select(s => s.Command).Append(search.BuildRowEstimate()).Where(c => c is not null).ToList();
            checkedConnectors += commands.Count > 0 ? 1 : 0;
            foreach (var command in commands)
            {
                Assert.True(classifier.Classify(descriptor.Id, command!.Text) == StatementIntent.Read, $"{descriptor.Id}: {command.Text}");
                Assert.DoesNotContain("100%", command.Text, StringComparison.Ordinal);
            }
        }

        Assert.True(checkedConnectors >= 8);
    }
}
