using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Security;
using Oracle.ManagedDataAccess.Client;

namespace MyDataAdministrator.IntegrationTests.Oracle;

/// <summary>
/// Creates, opens, closes and drops a pluggable database (ADR-MDA-092). <c>MDA_TEST_ORACLE_CDB</c> is the connection string of
/// an administrator on the root container; set only by oracle.yml.
/// </summary>
public sealed class OraclePluggableDatabaseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APluggableDatabase_IsCreatedOpenedClosedAndDropped()
    {
        var text = Environment.GetEnvironmentVariable("MDA_TEST_ORACLE_CDB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(text), "MDA_TEST_ORACLE_CDB is not set: no Oracle container database.");
        var admin = new OracleConnectionStringBuilder(text);
        var parts = admin.DataSource.Split('/');
        var connector = new OracleConnector(TimeProvider.System);
        using var secret = new SecretLease(admin.Password.ToCharArray());
        var options = new ConnectionOptions(
            parts[0], parts[1], admin.UserID, secret, false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>());
        var opened = await connector.ConnectionFactory.OpenAsync(options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var catalog = connector.Catalog!;
        const string Name = "MDAPDB";
        var values = new Dictionary<string, string>
        {
            ["name"] = Name,
            ["admin_user"] = "MDAADMIN",
            ["admin_password"] = "Mda_pdb_1",
            ["create_file_dest"] = "/opt/oracle/oradata/FREE",
        };

        await RunAsync(connector, session, catalog.BuildAction(CatalogFolderKind.Databases, CatalogActionKind.Create, null, values).Value.Text);
        try
        {
            var item = await FindAsync(catalog, session, Name);
            await RunAsync(connector, session, Script(catalog, CatalogActionKind.Enable, item));
            Assert.True((await FindAsync(catalog, session, Name)).Enabled);
            await RunAsync(connector, session, Script(catalog, CatalogActionKind.Disable, item));
            Assert.False((await FindAsync(catalog, session, Name)).Enabled);
        }
        finally
        {
            await RunAsync(connector, session, Script(catalog, CatalogActionKind.Drop, await FindAsync(catalog, session, Name)));
        }
    }

    private static string Script(ICatalogProvider catalog, CatalogActionKind action, CatalogItem item) =>
        catalog.BuildAction(CatalogFolderKind.Databases, action, item, new Dictionary<string, string>()).Value.Text;

    private static async Task<CatalogItem> FindAsync(ICatalogProvider catalog, IDatabaseSession session, string name)
    {
        var listed = await catalog.ListAsync(session, CatalogFolderKind.Databases, Ct);
        Assert.True(listed.IsSuccess, listed.Error?.Message);
        return Assert.Single(listed.Value.Items, i => i.Name == name);
    }

    private static async Task RunAsync(OracleConnector connector, IDatabaseSession session, string sql)
    {
        var run = await connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 600, false), null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
    }
}
