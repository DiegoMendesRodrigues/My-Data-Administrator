using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>The common connector suite against a temporary SQLite file.</summary>
public sealed class SqliteConnectorContractTests : ConnectorContractTests
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-contract", Guid.NewGuid().ToString("N"));

    private string DatabasePath => Path.Combine(_directory, "contract.db");

    protected override string LongRunningSql =>
        "WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c) SELECT count(*) FROM c";

    protected override IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples =>
    [
        (DatabaseObjectKind.Trigger, "mda_drop_trg", "CREATE TRIGGER mda_drop_trg AFTER INSERT ON contract_items BEGIN SELECT 1; END"),
    ];

    protected override (string Create, string Drop, string Name, string Script)? TriggerSample =>
        ("CREATE TRIGGER mda_trg AFTER INSERT ON contract_items BEGIN SELECT 1; END", "DROP TRIGGER mda_trg", "mda_trg", "BEGIN SELECT 1; END");

    protected override async Task<IDatabaseConnector> CreateConnectorAsync()
    {
        Directory.CreateDirectory(_directory);
        await using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE contract_items (id INTEGER PRIMARY KEY, name TEXT NOT NULL);" +
            "INSERT INTO contract_items (name) VALUES ('alpha'), ('beta'), ('gamma');";
        await command.ExecuteNonQueryAsync(Ct);
        return new SqliteConnector(TimeProvider.System);
    }

    protected override ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null) =>
        new(DatabasePath, null, null, secret, readOnly, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    protected override ConnectionOptions UnreachableOptions(SecretLease? secret = null) =>
        ValidOptions(false, secret) with { Endpoint = Path.Combine(_directory, "missing.db") };

    protected override Task DisposeDatabaseAsync()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        return Task.CompletedTask;
    }
}
