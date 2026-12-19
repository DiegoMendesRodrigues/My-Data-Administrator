using Microsoft.Data.SqlClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.SqlServer;

/// <summary>A disposable database on the server named by <c>MDA_TEST_SQLSERVER</c>; skips the test without it.</summary>
public sealed class SqlServerServer : IAsyncLifetime
{
    private const string Variable = "MDA_TEST_SQLSERVER";

    public string Database { get; } = "mda_it_" + Guid.NewGuid().ToString("N")[..12];

    public SqlConnectionStringBuilder Admin { get; private set; } = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Skip($"{Variable} is not set: no SQL Server for the integration tests.");
        }

        Admin = new SqlConnectionStringBuilder(connectionString) { Pooling = false, InitialCatalog = "master" };
        await ExecuteAsync(Admin.ConnectionString, $"CREATE DATABASE [{Database}]");
    }

    public async ValueTask DisposeAsync()
    {
        if (Admin is not null)
        {
            await ExecuteAsync(
                Admin.ConnectionString,
                $"IF DB_ID(N'{Database}') IS NOT NULL BEGIN ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Database}]; END");
        }
    }

    public ConnectionOptions Options(bool readOnly = false, string? password = null) =>
        new(
            Admin.DataSource.Replace(',', ':'),
            Database,
            Admin.UserID,
            Admin.IntegratedSecurity && password is null ? null : new SecretLease((password ?? Admin.Password).ToCharArray()),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(15),
            new Dictionary<string, string>());

    /// <summary>Runs batches (separated by a line with GO) in the disposable database.</summary>
    public async Task SeedAsync(string script)
    {
        var connectionString = new SqlConnectionStringBuilder(Admin.ConnectionString) { InitialCatalog = Database }.ConnectionString;
        foreach (var batch in script.Split("\nGO", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            await ExecuteAsync(connectionString, batch);
        }
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
