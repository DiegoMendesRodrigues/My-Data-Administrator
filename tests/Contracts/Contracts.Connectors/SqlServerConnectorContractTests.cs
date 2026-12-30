using Microsoft.Data.SqlClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// Contract suite against a disposable SQL Server database. The server comes from
/// <c>MDA_TEST_SQLSERVER</c> (an admin connection string, set by the CI); without it the tests are skipped.
/// </summary>
public class SqlServerConnectorContractTests : ConnectorContractTests
{
    private const string Variable = "MDA_TEST_SQLSERVER";
    private readonly string _database = "mda_contract_" + Guid.NewGuid().ToString("N")[..12];
    private SqlConnectionStringBuilder? _admin;

    protected override (string Create, string Drop, string Name, string Script)? DataTypeSample =>
        ("CREATE TYPE contract_code FROM nvarchar(20) NOT NULL", "DROP TYPE contract_code", "contract_code", "FROM nvarchar(20) NOT NULL");

    protected override string LongRunningSql => "WAITFOR DELAY '00:00:30'";

    protected override IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples =>
    [
        (DatabaseObjectKind.Procedure, "mda_pr", "CREATE PROCEDURE mda_pr AS SELECT 1"),
        (DatabaseObjectKind.Function, "mda_fn", "CREATE FUNCTION mda_fn() RETURNS int AS BEGIN RETURN 1 END"),
        (DatabaseObjectKind.Sequence, "mda_seq", "CREATE SEQUENCE mda_seq"),
        (DatabaseObjectKind.DataType, "mda_type", "CREATE TYPE mda_type FROM int"),
        (DatabaseObjectKind.Synonym, "mda_syn", "CREATE SYNONYM mda_syn FOR contract_items"),
    ];

    protected override (string Create, string Drop, string Name, string Script)? TriggerSample =>
        ("CREATE TRIGGER mda_trg ON contract_items AFTER INSERT AS SET NOCOUNT ON", "DROP TRIGGER mda_trg", "mda_trg", "SET NOCOUNT ON");

    protected override (string Create, string Drop, string Name, string Script)? SynonymSample =>
        ("CREATE SYNONYM mda_syn FOR contract_items", "DROP SYNONYM mda_syn", "mda_syn", "CREATE SYNONYM [dbo].[mda_syn] FOR [contract_items]");

    protected override async Task<IDatabaseConnector> CreateConnectorAsync()
    {
        var connectionString = TestServers.ConnectionString(Variable, "contract tests");

        _admin = new SqlConnectionStringBuilder(connectionString) { Pooling = false, InitialCatalog = "master" };
        await ExecuteAsync(_admin.ConnectionString, $"CREATE DATABASE [{_database}]");
        var seeded = new SqlConnectionStringBuilder(_admin.ConnectionString) { InitialCatalog = _database };
        await ExecuteAsync(
            seeded.ConnectionString,
            "CREATE TABLE contract_items (id int IDENTITY(1,1) PRIMARY KEY, name nvarchar(100) NOT NULL);" +
            "INSERT INTO contract_items (name) VALUES (N'alpha'), (N'beta'), (N'gamma');");
        return Create();
    }

    protected virtual SqlServerConnector Create() => new(TimeProvider.System);

    protected override ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null) =>
        new(
            _admin!.DataSource.Replace(',', ':'),
            _database,
            _admin.UserID,
            secret ?? (_admin.IntegratedSecurity ? null : new SecretLease(_admin.Password.ToCharArray())),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(15),
            new Dictionary<string, string>());

    protected override ConnectionOptions UnreachableOptions(SecretLease? secret = null) =>
        ValidOptions(false, secret) with { Endpoint = "127.0.0.1:1", ConnectTimeout = TimeSpan.FromSeconds(3) };

    protected override async Task DisposeDatabaseAsync()
    {
        if (_admin is not null)
        {
            await ExecuteAsync(
                _admin.ConnectionString,
                $"IF DB_ID(N'{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END");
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
