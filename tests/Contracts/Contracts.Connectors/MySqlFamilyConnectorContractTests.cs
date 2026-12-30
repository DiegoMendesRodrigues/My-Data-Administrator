using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;
using MySqlConnector;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// Contract suite against a disposable MySQL or MariaDB database. The server comes from an
/// environment variable holding an admin connection string (set by the CI); without it the tests are skipped.
/// </summary>
public abstract class MySqlFamilyConnectorContractTests : ConnectorContractTests
{
    protected override IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples =>
    [
        (DatabaseObjectKind.Procedure, "mda_pr", "CREATE PROCEDURE mda_pr() SELECT 1"),
        (DatabaseObjectKind.Function, "mda_fn", "CREATE FUNCTION mda_fn() RETURNS INTEGER DETERMINISTIC RETURN 1"),
        (DatabaseObjectKind.Trigger, "mda_drop_trg", "CREATE TRIGGER mda_drop_trg BEFORE INSERT ON contract_items FOR EACH ROW SET NEW.name = TRIM(NEW.name)"),
    ];

    protected override (string Create, string Drop, string Name, string Script)? TriggerSample =>
        ("CREATE TRIGGER mda_trg BEFORE INSERT ON contract_items FOR EACH ROW SET NEW.name = TRIM(NEW.name)", "DROP TRIGGER mda_trg", "mda_trg", "TRIM(NEW.name)");

    private readonly string _database = "mda_contract_" + Guid.NewGuid().ToString("N")[..12];
    private MySqlConnectionStringBuilder? _admin;

    protected override string LongRunningSql => "SELECT SLEEP(30)";

    protected abstract string Variable { get; }

    protected abstract IDatabaseConnector Create();

    protected override async Task<IDatabaseConnector> CreateConnectorAsync()
    {
        var connectionString = TestServers.ConnectionString(Variable, "contract tests");

        _admin = new MySqlConnectionStringBuilder(connectionString) { Pooling = false };
        await ExecuteAsync(_admin.ConnectionString, $"CREATE DATABASE `{_database}`");
        var seeded = new MySqlConnectionStringBuilder(_admin.ConnectionString) { Database = _database };
        await ExecuteAsync(
            seeded.ConnectionString,
            "CREATE TABLE contract_items (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(100) NOT NULL);" +
            "INSERT INTO contract_items (name) VALUES ('alpha'), ('beta'), ('gamma');");
        return Create();
    }

    protected override ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null) =>
        new(
            $"{_admin!.Server}:{_admin.Port}",
            _database,
            _admin.UserID,
            secret ?? new SecretLease(_admin.Password.ToCharArray()),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(10),
            new Dictionary<string, string>());

    protected override ConnectionOptions UnreachableOptions(SecretLease? secret = null) =>
        ValidOptions(false, secret) with { Endpoint = "127.0.0.1:1", ConnectTimeout = TimeSpan.FromSeconds(3) };

    protected override async Task DisposeDatabaseAsync()
    {
        if (_admin is not null)
        {
            await ExecuteAsync(_admin.ConnectionString, $"DROP DATABASE IF EXISTS `{_database}`");
        }
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}

/// <summary>Contract suite against MySQL (<c>MDA_TEST_MYSQL</c>).</summary>
public sealed class MySqlConnectorContractTests : MySqlFamilyConnectorContractTests
{
    protected override string Variable => "MDA_TEST_MYSQL";

    protected override IDatabaseConnector Create() => new MySqlServerConnector(TimeProvider.System);
}

/// <summary>Contract suite against MariaDB (<c>MDA_TEST_MARIADB</c>).</summary>
public sealed class MariaDbConnectorContractTests : MySqlFamilyConnectorContractTests
{
    protected override string Variable => "MDA_TEST_MARIADB";

    protected override IDatabaseConnector Create() => new MariaDbConnector(TimeProvider.System);
}
