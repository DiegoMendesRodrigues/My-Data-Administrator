using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>The common connector suite against a temporary DuckDB file (in process, no server).</summary>
public sealed class DuckDbConnectorContractTests : ConnectorContractTests
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-contract", Guid.NewGuid().ToString("N"));

    private string DatabasePath => Path.Combine(_directory, "contract.duckdb");

    protected override (string Create, string Drop, string Name, string Script)? DataTypeSample =>
        ("CREATE TYPE contract_mood AS ENUM ('sad', 'happy')", "DROP TYPE contract_mood", "contract_mood", "ENUM ('sad', 'happy')");

    protected override IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples =>
    [
        (DatabaseObjectKind.Function, "mda_fn", "CREATE MACRO mda_fn(a) AS a + 1"),
        (DatabaseObjectKind.Function, "mda_table_fn", "CREATE MACRO mda_table_fn() AS TABLE SELECT 1 AS x"),
        (DatabaseObjectKind.Sequence, "mda_seq", "CREATE SEQUENCE mda_seq"),
        (DatabaseObjectKind.DataType, "mda_enum", "CREATE TYPE mda_enum AS ENUM ('a')"),
    ];

    protected override string LongRunningSql => "SELECT count(*) FROM range(100000000000)";

    protected override string InsertItemSql => "INSERT INTO contract_items (name) VALUES ($name)";

    protected override string SelectItemByIdSql => "SELECT name FROM contract_items WHERE id = $id";

    protected override Task<IDatabaseConnector> CreateConnectorAsync()
    {
        Directory.CreateDirectory(_directory);
        using (var connection = new DuckDBConnection($"Data Source={DatabasePath}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE SEQUENCE contract_ids;
                CREATE TABLE contract_items (id INTEGER PRIMARY KEY DEFAULT nextval('contract_ids'), name VARCHAR NOT NULL);
                INSERT INTO contract_items (name) VALUES ('alpha'), ('beta'), ('gamma');
                """;
            command.ExecuteNonQuery();
        }

        return Task.FromResult<IDatabaseConnector>(new DuckDbConnector(TimeProvider.System));
    }

    protected override ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null) =>
        new(DatabasePath, null, null, secret, readOnly, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    protected override ConnectionOptions UnreachableOptions(SecretLease? secret = null) =>
        ValidOptions(false, secret) with { Endpoint = Path.Combine(_directory, "missing.duckdb") };

    protected override Task DisposeDatabaseAsync()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        return Task.CompletedTask;
    }
}
