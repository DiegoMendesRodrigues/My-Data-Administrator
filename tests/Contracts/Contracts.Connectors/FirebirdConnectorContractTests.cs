using FirebirdSql.Data.FirebirdClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// Contract suite against a disposable Firebird database. The server comes from <c>MDA_TEST_FIREBIRD</c>: a FirebirdClient
/// connection string of SYSDBA to an existing database (the tests create and drop a sibling file); set by the CI.
/// </summary>
public sealed class FirebirdConnectorContractTests : ConnectorContractTests
{
    private const string Variable = "MDA_TEST_FIREBIRD";
    private readonly string _name = "mda_contract_" + Guid.NewGuid().ToString("N")[..12] + ".fdb";
    private FbConnectionStringBuilder? _admin;
    private string _path = string.Empty;

    // No sleep function: a cross join of the system types runs for far longer than the test waits.
    protected override IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples =>
    [
        (DatabaseObjectKind.Procedure, "MDA_PR", "CREATE PROCEDURE mda_pr AS BEGIN END"),
        (DatabaseObjectKind.Function, "MDA_FN", "CREATE FUNCTION mda_fn RETURNS INTEGER AS BEGIN RETURN 1; END"),
        (DatabaseObjectKind.Sequence, "MDA_SEQ", "CREATE SEQUENCE mda_seq"),
        (DatabaseObjectKind.Package, "MDA_PKG", "CREATE PACKAGE mda_pkg AS BEGIN PROCEDURE p; END"),
        (DatabaseObjectKind.DataType, "MDA_DOM", "CREATE DOMAIN mda_dom AS INTEGER"),
        (DatabaseObjectKind.Trigger, "MDA_DROP_TRG", "CREATE TRIGGER mda_drop_trg FOR contract_items BEFORE INSERT AS BEGIN END"),
    ];

    protected override string LongRunningSql => "SELECT COUNT(*) FROM RDB$TYPES a, RDB$TYPES b, RDB$TYPES c, RDB$TYPES d";

    protected override string OddColumn => "na me";

    protected override string LiteralSelectSuffix => " FROM RDB$DATABASE";

    protected override (string Create, string Drop, string Name, string Script)? TriggerSample =>
        ("CREATE TRIGGER mda_trg FOR contract_items BEFORE INSERT AS BEGIN NEW.name = TRIM(NEW.name); END",
         "DROP TRIGGER mda_trg", "MDA_TRG", "NEW.name = TRIM(NEW.name);");

    protected override PackageSample? Packages => new(
        [
            "CREATE PACKAGE mda_pkg AS BEGIN FUNCTION answer RETURNS INTEGER; END",
            "CREATE PACKAGE BODY mda_pkg AS BEGIN FUNCTION answer RETURNS INTEGER AS BEGIN RETURN 42; END END",
            "CREATE PACKAGE mda_spec AS BEGIN PROCEDURE nothing; END",
        ],
        ["DROP PACKAGE mda_pkg", "DROP PACKAGE mda_spec"],
        "MDA_PKG", "MDA_SPEC", "FUNCTION answer RETURNS INTEGER;", "RETURN 42;", "firebird");

    [Fact]
    public async Task UsersAndRoles_AreCreatedReadAndDropped()
    {
        var connector = new FirebirdConnector(TimeProvider.System);
        using var secret = new SecretLease(_admin!.Password.ToCharArray());
        var opened = await connector.ConnectionFactory.OpenAsync(ValidOptions(false, secret), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;

        await AccessRoundTrip.RunAsync(connector, session, Ct);
    }

    [Fact]
    public async Task CreateDatabase_GoesThroughTheDriver_AndNeverOverwrites()
    {
        var connector = new FirebirdConnector(TimeProvider.System);
        var path = _path + ".new";
        var values = new Dictionary<string, string> { ["path"] = path, ["page_size"] = "8192", ["charset"] = "UTF8" };
        using var secret = new SecretLease(_admin!.Password.ToCharArray());
        var options = ValidOptions(false, secret);

        var first = await connector.Catalog!.RunThroughDriverAsync(options, CatalogFolderKind.Databases, CatalogActionKind.Create, values, Ct);
        var second = await connector.Catalog!.RunThroughDriverAsync(options, CatalogFolderKind.Databases, CatalogActionKind.Create, values, Ct);

        try
        {
            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.Equal("firebird.create_database_failed", second.Error?.Code);
        }
        finally
        {
            FbConnection.DropDatabase(new FbConnectionStringBuilder(_admin.ConnectionString) { Database = path }.ConnectionString);
        }
    }

    protected override async Task<IDatabaseConnector> CreateConnectorAsync()
    {
        _admin = new FbConnectionStringBuilder(TestServers.ConnectionString(Variable, "contract tests")) { Pooling = false };
        var directory = _admin.Database.Replace('\\', '/');
        _path = directory[..(directory.LastIndexOf('/') + 1)] + _name;
        var seeded = new FbConnectionStringBuilder(_admin.ConnectionString) { Database = _path };
        FbConnection.CreateDatabase(seeded.ConnectionString, overwrite: true);
        await ExecuteAsync(seeded.ConnectionString, "CREATE TABLE contract_items (id INTEGER GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name VARCHAR(100) NOT NULL)");
        await ExecuteAsync(seeded.ConnectionString, "INSERT INTO contract_items (name) VALUES ('alpha')");
        await ExecuteAsync(seeded.ConnectionString, "INSERT INTO contract_items (name) VALUES ('beta')");
        await ExecuteAsync(seeded.ConnectionString, "INSERT INTO contract_items (name) VALUES ('gamma')");
        return new FirebirdConnector(TimeProvider.System);
    }

    protected override ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null) =>
        new(
            $"{_admin!.DataSource}:{_admin.Port}",
            _path,
            _admin.UserID,
            secret ?? new SecretLease(_admin.Password.ToCharArray()),
            readOnly,
            RequireTls: false,
            TimeSpan.FromSeconds(10),
            new Dictionary<string, string>());

    protected override ConnectionOptions UnreachableOptions(SecretLease? secret = null) =>
        ValidOptions(false, secret) with { Endpoint = "127.0.0.1:1", ConnectTimeout = TimeSpan.FromSeconds(3) };

    protected override Task DisposeDatabaseAsync()
    {
        if (_admin is null)
        {
            return Task.CompletedTask;
        }

        var target = new FbConnectionStringBuilder(_admin.ConnectionString) { Database = _path };
        FbConnection.ClearAllPools();
        FbConnection.DropDatabase(target.ConnectionString);
        return Task.CompletedTask;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new FbConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new FbCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
