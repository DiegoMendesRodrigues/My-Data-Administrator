using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Security;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>A disposable database on the server named by <c>MDA_TEST_POSTGRES</c>; skips the test without it.</summary>
public sealed class PostgreSqlServer : IAsyncLifetime
{
    private const string Variable = "MDA_TEST_POSTGRES";

    public string Database { get; } = "mda_it_" + Guid.NewGuid().ToString("N")[..12];

    public NpgsqlConnectionStringBuilder Admin { get; private set; } = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Skip($"{Variable} is not set: no PostgreSQL server for the integration tests.");
        }

        Admin = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        await ExecuteAsync(Admin.ConnectionString, $"CREATE DATABASE {Database}");
    }

    public async ValueTask DisposeAsync()
    {
        if (Admin is not null)
        {
            await ExecuteAsync(Admin.ConnectionString, $"DROP DATABASE IF EXISTS {Database} WITH (FORCE)");
        }
    }

    public ConnectionOptions Options(bool readOnly = false, string? password = null) =>
        new(
            $"{Admin.Host}:{Admin.Port}",
            Database,
            Admin.Username,
            new SecretLease((password ?? Admin.Password ?? string.Empty).ToCharArray()),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(10),
            new Dictionary<string, string>());

    public Task SeedAsync(string sql) =>
        ExecuteAsync(new NpgsqlConnectionStringBuilder(Admin.ConnectionString) { Database = Database }.ConnectionString, sql);

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
