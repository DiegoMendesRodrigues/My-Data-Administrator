using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Odbc;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

public sealed class OdbcTests
{
    private static ConnectionOptions Options(string endpoint, string? attributes = null) => new(
        endpoint, "shop", "ana", null, false, false, TimeSpan.FromSeconds(5),
        attributes is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["attributes"] = attributes })
    {
        ConnectionId = ConnectionId.New(),
    };

    [Fact]
    public void TheConnectionStringBracesWhatWouldBeReadAsSyntax()
    {
        var built = OdbcConnectionString.Build(Options("DRIVER=PostgreSQL Unicode", "Server=db;Port=5432;App=a}b(1)"));

        Assert.Equal("DRIVER={PostgreSQL Unicode};Database=shop;Server=db;Port=5432;App={a}}b(1)};UID=ana;", built.Value);
    }

    [Theory]
    [InlineData("localhost", null, "odbc.source_invalid")]
    [InlineData("DSN=x;Uid=y", null, "odbc.source_invalid")]
    [InlineData("DSN=x", "PWD=secret", "odbc.option_sensitive")]
    [InlineData("DSN=x", "Server=a;Password=b", "odbc.option_sensitive")]
    [InlineData("DSN=x", "SAVEFILE=c:\\x.dsn", "odbc.attribute_invalid")]
    [InlineData("DSN=x", "DSN=other", "odbc.attribute_invalid")]
    [InlineData("DSN=x", "nothing", "odbc.attribute_invalid")]
    public void WhatCouldOverrideTheFormOrCarryASecretIsRefused(string endpoint, string? attributes, string code) =>
        Assert.Equal(code, OdbcConnectionString.Build(Options(endpoint, attributes)).Error!.Code);

    [Fact]
    public void TheSourcesAreTheSectionNamesOfTheIniFiles()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "[ODBC Data Sources]\nshop=x\n[shop]\nPassword=secret\n[ledger]\n");

            Assert.Equal(["DSN=ledger", "DSN=shop"], OdbcSources.FromFiles([("DSN", file), ("DRIVER", file + ".missing")]));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void APageBindsByPositionInTheOrderOfTheText_AndTheExecutorSkipsTheRows()
    {
        var builder = new RelationalBrowseBuilder(BrowseDialect.Odbc);
        var id = RelationalObjectId.Create(DatabaseObjectKind.Table, "dbo", "items").Value;
        var command = builder.BuildPageCommand(new DataPageQuery(
            id,
            [new BrowseColumn("id", false, BrowseValueKind.Integer), new BrowseColumn("name", false, BrowseValueKind.Text)],
            [new BrowseSort("id", true)],
            [new BrowseFilter("name", BrowseOperator.StartsWith, "a"), new BrowseFilter("id", BrowseOperator.Greater, 3)],
            10,
            null,
            20)).Value;

        Assert.Equal(
            "SELECT \"id\", \"name\" FROM \"dbo\".\"items\" WHERE CAST(\"name\" AS VARCHAR(4000)) LIKE ? ESCAPE '!' AND \"id\" > ? ORDER BY \"id\" DESC",
            command.Text);
        Assert.Equal(["a%", 3], command.Parameters.Values);
        Assert.Equal((20, 11), (command.SkipRows, command.MaxRows));
    }

    [Fact]
    public void EverythingThatWritesIsUnsupported()
    {
        var connector = new OdbcConnector(TimeProvider.System);
        var manifest = connector.GetManifest(new ConnectionContext(
            ConnectionId.New(), new ConnectorId("odbc"), Domain.Connections.EnvironmentKind.Development, false, null));

        Assert.All(
            manifest.Capabilities.Where(c => c.Key is CapabilityKeys.DataEdit or CapabilityKeys.DataImport or CapabilityKeys.SchemaSync),
            c => Assert.Equal(CapabilityState.Unsupported, c.State));
        Assert.False(connector.Descriptor.NamedParameters);
    }
}
