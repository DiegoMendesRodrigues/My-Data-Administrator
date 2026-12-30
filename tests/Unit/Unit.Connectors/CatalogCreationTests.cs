using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Db2;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.Oracle;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Creating databases from the catalog folders (ADR-MDA-092): the generated text and the values refused.</summary>
public sealed class CatalogCreationTests
{
    private static ICatalogProvider Oracle => new OracleConnector(TimeProvider.System).Catalog!;

    private static ICatalogProvider Firebird => new FirebirdConnector(TimeProvider.System).Catalog!;

    private static ICatalogProvider Db2 => new Db2Connector(TimeProvider.System).Catalog!;

    private static BuildingBlocks.Result<CatalogScript> Create(ICatalogProvider catalog, params (string Name, string Value)[] values) =>
        catalog.BuildAction(CatalogFolderKind.Databases, CatalogActionKind.Create, null, values.ToDictionary(v => v.Name, v => v.Value));

    [Fact]
    public void Oracle_CreatesAPluggableDatabase_WithThePasswordMasked()
    {
        var script = Create(Oracle, ("name", "SALES"), ("admin_user", "BOSS"), ("admin_password", "pw1"), ("create_file_dest", "/opt/o'data")).Value;

        Assert.Equal("CREATE PLUGGABLE DATABASE \"SALES\" ADMIN USER \"BOSS\" IDENTIFIED BY \"pw1\" CREATE_FILE_DEST = '/opt/o''data'", script.Text);
        Assert.DoesNotContain("pw1", script.DisplayText, StringComparison.Ordinal);
    }

    [Fact]
    public void Oracle_RefusesAPasswordThatWouldCloseTheQuotes() =>
        Assert.True(Create(Oracle, ("name", "SALES"), ("admin_user", "BOSS"), ("admin_password", "a\" x")).IsFailure);

    [Fact]
    public void Firebird_WritesThePathAsALiteral_AndRunsThroughTheDriver()
    {
        var script = Create(Firebird, ("path", "/data/o'k.fdb"), ("page_size", "16384"), ("charset", "UTF8")).Value;

        Assert.Equal("CREATE DATABASE '/data/o''k.fdb' PAGE_SIZE 16384 DEFAULT CHARACTER SET UTF8", script.Text);
        Assert.True(Firebird.RunsThroughDriver(CatalogFolderKind.Databases, CatalogActionKind.Create));
    }

    [Theory]
    [InlineData("/data/a;b.fdb", "8192")]
    [InlineData("/data/a.fdb", "4096")]
    public void Firebird_RefusesBadValues(string path, string pageSize) =>
        Assert.True(Create(Firebird, ("path", path), ("page_size", pageSize), ("charset", "UTF8")).IsFailure);

    [Fact]
    public void Db2_OnlyShowsTheCommand()
    {
        var script = Create(Db2, ("name", "sales")).Value;

        Assert.Equal("db2 create database SALES using codeset UTF-8 territory US", script.Text);
        Assert.True(Db2.Folders.First(f => f.Kind == CatalogFolderKind.Databases).Actions.Single().CopyOnly);
    }

    [Theory]
    [InlineData("toolongname")]
    [InlineData("a b")]
    [InlineData("1abc")]
    public void Db2_RefusesNamesTheCommandCannotTake(string name) => Assert.True(Create(Db2, ("name", name)).IsFailure);
}
