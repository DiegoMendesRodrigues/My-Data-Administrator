using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Db2;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The Db2 flavor of the shared builders, its native types, error mapping and connection string (ADR-MDA-040).</summary>
public sealed class Db2DialectTests
{
    private static readonly RelationalAdminBuilder Admin = new(BrowseDialect.Db2, AdminFlavor.Db2);
    private static readonly Db2Provider Provider = new("db2", "Db2");

    private static string Table(string name) => RelationalObjectId.Create(DatabaseObjectKind.Table, "APP", name).Value;

    [Theory]
    [InlineData("INTEGER", 4, 0, "INTEGER")]
    [InlineData("VARCHAR", 40, 0, "VARCHAR(40)")]
    [InlineData("CHARACTER", 8, 0, "CHAR(8)")]
    [InlineData("DECIMAL", 10, 2, "DECIMAL(10,2)")]
    [InlineData("TIMESTAMP", 10, 6, "TIMESTAMP(6)")]
    [InlineData("CLOB", 1048576, 0, "CLOB(1048576)")]
    [InlineData("BIGINT", 8, 0, "BIGINT")]
    public void Native_types_are_rebuilt_from_the_catalog(string name, int length, int scale, string expected) =>
        Assert.Equal(expected, Db2Types.Format(name, length, scale));

    [Fact]
    public void Truncate_asks_for_immediate()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.TruncateTable, Table("ITEMS"), null, null, null, false));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("TRUNCATE TABLE \"APP\".\"ITEMS\" IMMEDIATE", result.Value.Text);
    }

    [Fact]
    public void Rename_never_qualifies_the_new_name()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.RenameTable, Table("ITEMS"), "OTHER", null, null, false));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("RENAME TABLE \"APP\".\"ITEMS\" TO \"OTHER\"", result.Value.Text);
    }

    [Fact]
    public void Drop_index_is_qualified_by_the_schema()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropIndex, Table("ITEMS"), "IX_NAME", null, null, false));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("DROP INDEX \"APP\".\"IX_NAME\"", result.Value.Text);
    }

    [Fact]
    public void Browse_pages_with_offset_fetch()
    {
        var name = new BrowseColumn("NAME", false, BrowseValueKind.Text);
        var result = new RelationalBrowseBuilder(BrowseDialect.Db2).BuildPageCommand(new DataPageQuery(Table("ITEMS"), [name], [], [], 50, null, 0));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("SELECT \"NAME\" FROM \"APP\".\"ITEMS\" ORDER BY 1 OFFSET 0 ROWS FETCH NEXT 51 ROWS ONLY", result.Value.Text);
    }

    [Theory]
    [InlineData("SELECT 1 FROM SYSIBM.SYSDUMMY1;", "SELECT 1 FROM SYSIBM.SYSDUMMY1")]
    [InlineData("DELETE FROM t ;; ", "DELETE FROM t")]
    [InlineData("BEGIN SELECT 1 FROM SYSIBM.SYSDUMMY1; END;", "BEGIN SELECT 1 FROM SYSIBM.SYSDUMMY1; END;")]
    public void A_trailing_semicolon_goes_except_after_a_block(string text, string expected) =>
        Assert.Equal(expected, Provider.PrepareCommandText(text));

    [Fact]
    public void Errors_of_the_helper_become_typed_errors()
    {
        Assert.Equal(ErrorCategory.Dependency, Provider.MapException(new RemoteDbException(RemoteFailureKind.ClientLibraryMissing, "x")).Category);
        Assert.Equal(ErrorCategory.Network, Provider.MapException(new RemoteDbException(RemoteFailureKind.HostCrashed, "x")).Category);
        Assert.Equal(ErrorCategory.Timeout, Provider.MapException(new RemoteDbException(RemoteFailureKind.CancelTimeout, "x")).Category);
        Assert.Equal(ErrorCategory.Syntax, Provider.MapException(new RemoteDbException(RemoteFailureKind.Driver, "x", "42601", -104)).Category);
        Assert.Equal(ErrorCategory.NotFound, Provider.MapException(new RemoteDbException(RemoteFailureKind.Driver, "x", "42704", -204)).Category);
        Assert.Equal(ErrorCategory.Constraint, Provider.MapException(new RemoteDbException(RemoteFailureKind.Driver, "x", "23505", -803)).Category);
        Assert.Equal(ErrorCategory.Authentication, Provider.MapException(new RemoteDbException(RemoteFailureKind.Driver, "x", "08001", -30082)).Category);
        Assert.Equal(Error.Cancelled, Provider.MapException(new RemoteDbException(RemoteFailureKind.Driver, "x", "57014", -952)));
    }

    [Fact]
    public void The_connection_string_carries_the_secret_only_in_memory_and_quotes_special_characters()
    {
        var factory = new Db2ConnectionFactory(Provider, TimeProvider.System, "db2", "SELECT 1", new HostLaunchOptions("host"));
        var options = new ConnectionOptions(
            "db.example.com:50001", "SAMPLE", "admin", new SecretLease("a;b\"c".ToCharArray()), false, true, TimeSpan.FromSeconds(10), new Dictionary<string, string>());
        var built = factory.BuildConnectionString(options);
        Assert.True(built.IsSuccess, built.Error?.Message);
        Assert.Contains("Server=db.example.com:50001", built.Value, StringComparison.Ordinal);
        Assert.Contains("Security=SSL", built.Value, StringComparison.Ordinal);
        Assert.Contains("PWD=\"a;b\"\"c\"", built.Value, StringComparison.Ordinal);

        foreach (var password in new[] { "'abc'", " abc", "abc " })
        {
            var quoted = factory.BuildConnectionString(options with { Secret = new SecretLease(password.ToCharArray()) });
            Assert.EndsWith("PWD=\"" + password + "\"", quoted.Value, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("", "SAMPLE")]
    [InlineData("db", "")]
    [InlineData("db", "bad name;x")]
    public void An_incomplete_profile_is_refused(string endpoint, string database)
    {
        var factory = new Db2ConnectionFactory(Provider, TimeProvider.System, "db2", "SELECT 1", new HostLaunchOptions("host"));
        var options = new ConnectionOptions(endpoint, database, "u", null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());
        Assert.True(factory.BuildConnectionString(options).IsFailure);
    }

    [Fact]
    public void The_client_path_must_be_an_existing_absolute_folder()
    {
        var factory = new Db2ConnectionFactory(Provider, TimeProvider.System, "db2", "SELECT 1");
        ConnectionOptions With(string path) =>
            new("db", "SAMPLE", "u", null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string> { [Db2ConnectionFactory.ClientPathOption] = path });
        Assert.True(factory.BuildLaunch(With("relative")).IsFailure);
        Assert.True(factory.BuildLaunch(With(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")))).IsFailure);
        var launch = factory.BuildLaunch(With(Path.GetTempPath()));
        Assert.True(launch.IsSuccess, launch.Error?.Message);
        Assert.Equal(Path.GetTempPath(), launch.Value.NativeLibraryDirectory);
    }

    [Fact]
    public void Manifest_declares_no_schema_sync_and_reads_only_in_a_read_only_profile()
    {
        var connector = new Db2Connector(TimeProvider.System);
        var manifest = connector.GetManifest(new(ConnectionId.New(), new ConnectorId("db2"), EnvironmentKind.Local, true, null));
        Assert.Equal(CapabilityState.Unsupported, manifest.Capabilities.Single(c => c.Key == CapabilityKeys.SchemaSync).State);
        Assert.Equal(CapabilityState.ReadOnly, manifest.Capabilities.Single(c => c.Key == CapabilityKeys.QueryExecute).State);
        Assert.Contains(Db2ConnectionFactory.ClientPathOption, connector.Descriptor.ProviderOptionKeys!);
    }
}
