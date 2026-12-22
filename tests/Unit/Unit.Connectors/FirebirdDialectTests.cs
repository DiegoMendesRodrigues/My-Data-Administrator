using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The Firebird flavor of the shared builders and its native types (ADR-MDA-033).</summary>
public sealed class FirebirdDialectTests
{
    private static readonly RelationalAdminBuilder Admin = new(BrowseDialect.Firebird, AdminFlavor.Firebird);

    private static string Table(string name) => RelationalObjectId.Create(DatabaseObjectKind.Table, name).Value;

    [Theory]
    [InlineData(8, 0, 0, 0, "INTEGER")]
    [InlineData(16, 0, 18, 0, "BIGINT")]
    [InlineData(8, 1, 9, -2, "NUMERIC(9,2)")]
    [InlineData(16, 2, 18, -4, "DECIMAL(18,4)")]
    [InlineData(37, 0, 0, 0, "VARCHAR(40)")]
    [InlineData(14, 0, 0, 0, "CHAR(40)")]
    [InlineData(261, 1, 0, 0, "BLOB SUB_TYPE TEXT")]
    [InlineData(261, 0, 0, 0, "BLOB SUB_TYPE BINARY")]
    [InlineData(27, 0, 0, 0, "DOUBLE PRECISION")]
    [InlineData(35, 0, 0, 0, "TIMESTAMP")]
    [InlineData(23, 0, 0, 0, "BOOLEAN")]
    public void Native_types_are_rebuilt_from_the_catalog(int fieldType, int subType, int precision, int scale, string expected) =>
        Assert.Equal(expected, FirebirdTypes.Format(fieldType, subType, precision, scale, 40, 40));

    [Theory]
    [InlineData("DEFAULT 5", "5")]
    [InlineData("  default 'x'", "'x'")]
    [InlineData("DEFAULT NULL", null)]
    [InlineData(null, null)]
    public void Defaults_lose_the_keyword(string? source, string? expected) => Assert.Equal(expected, FirebirdTypes.CleanDefault(source));

    [Theory]
    [InlineData(335544451, "40001", ErrorCategory.Conflict)]
    [InlineData(335544450, "HY000", ErrorCategory.Provider)]
    [InlineData(335544634, "42000", ErrorCategory.Syntax)]
    [InlineData(335544472, "28000", ErrorCategory.Authentication)]
    [InlineData(335544352, "28000", ErrorCategory.Authorization)]
    public void Errors_follow_the_codes_of_the_server(int errorCode, string state, ErrorCategory expected) =>
        Assert.Equal(expected, new FirebirdProvider("firebird", "Firebird").MapCode(errorCode, state, "x").Category);

    [Fact]
    public void A_cancelled_statement_is_a_cancellation() =>
        Assert.Equal(Error.Cancelled, new FirebirdProvider("firebird", "Firebird").MapCode(335544794, "HY008", "x"));

    [Fact]
    public void Browse_pages_with_offset_fetch_and_named_parameters()
    {
        var name = new BrowseColumn("NAME", false, BrowseValueKind.Text);
        var result = new RelationalBrowseBuilder(BrowseDialect.Firebird).BuildPageCommand(
            new DataPageQuery(Table("ITEMS"), [name], [], [], 50, null, 0));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("SELECT \"NAME\" FROM \"ITEMS\" ORDER BY 1 OFFSET 0 ROWS FETCH NEXT 51 ROWS ONLY", result.Value.Text);
    }

    [Fact]
    public void Truncate_is_a_delete_with_a_note()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.TruncateTable, Table("ITEMS"), null, null, null, false));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("DELETE FROM \"ITEMS\"", result.Value.Text);
        Assert.Contains(RelationalAdminBuilder.NoteTruncateIsDelete, result.Value.Notes);
    }

    [Fact]
    public void Rename_is_unsupported()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.RenameTable, Table("ITEMS"), "OTHER", null, null, false));
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Drop_index_has_no_table()
    {
        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropIndex, Table("ITEMS"), "IX_NAME", null, null, false));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("DROP INDEX \"IX_NAME\"", result.Value.Text);
    }

    [Fact]
    public void Manifest_has_no_rename_and_reads_only_in_a_read_only_profile()
    {
        var connector = new FirebirdConnector(TimeProvider.System);
        var manifest = connector.GetManifest(new(ConnectionId.New(), new ConnectorId("firebird"), EnvironmentKind.Local, true, null));
        Assert.Equal(CapabilityState.Unsupported, manifest.Capabilities.Single(c => c.Key == CapabilityKeys.AdminTableRename).State);
        Assert.Equal(CapabilityState.ReadOnly, manifest.Capabilities.Single(c => c.Key == CapabilityKeys.QueryExecute).State);
    }
}
