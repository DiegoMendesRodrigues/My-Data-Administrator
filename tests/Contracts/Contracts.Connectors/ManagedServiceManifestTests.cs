using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>What sets each managed service apart from the connector it reuses (ADR-MDA-030).</summary>
public sealed class ManagedServiceManifestTests
{
    private static CapabilityManifest Manifest(IDatabaseConnector connector) =>
        connector.CapabilityProvider.GetManifest(new ConnectionContext(
            ConnectionId.New(), new ConnectorId(connector.Descriptor.Id), EnvironmentKind.Development, false, null));

    private static CapabilityState State(CapabilityManifest manifest, string key) => manifest.Capabilities.Single(c => c.Key == key).State;

    [Fact]
    public void EachService_HasItsOwnIdAndManifest()
    {
        var connectors = new IDatabaseConnector[]
        {
            new AuroraPostgreSqlConnector(TimeProvider.System), new AlloyDbConnector(TimeProvider.System), new CloudSqlPostgreSqlConnector(TimeProvider.System),
            new AuroraMySqlConnector(TimeProvider.System), new CloudSqlMySqlConnector(TimeProvider.System), new SingleStoreConnector(TimeProvider.System),
            new AzureSqlConnector(TimeProvider.System), new AzureSqlManagedInstanceConnector(TimeProvider.System), new CloudSqlSqlServerConnector(TimeProvider.System),
        };

        Assert.Equal(connectors.Length, connectors.Select(c => c.Descriptor.Id).Distinct().Count());
        Assert.All(connectors, c => Assert.Equal(c.Descriptor.Id, Manifest(c).ConnectorId));
    }

    [Fact]
    public void AzureSqlDatabase_BrowsesOnlyItsOwnDatabase_WhileTheManagedInstanceBrowsesAll()
    {
        Assert.Equal(CapabilityState.Partial, State(Manifest(new AzureSqlConnector(TimeProvider.System)), CapabilityKeys.MetadataBrowse));
        Assert.Equal(CapabilityState.Complete, State(Manifest(new AzureSqlManagedInstanceConnector(TimeProvider.System)), CapabilityKeys.MetadataBrowse));
    }

    [Fact]
    public void AzureServices_DoNotOfferTheBackupToAServerPath()
    {
        Assert.NotNull(new SqlServerConnector(TimeProvider.System).Backup);
        Assert.Null(((IDatabaseConnector)new AzureSqlConnector(TimeProvider.System)).Backup);
        Assert.Null(((IDatabaseConnector)new AzureSqlManagedInstanceConnector(TimeProvider.System)).Backup);
    }

    [Fact]
    public void AzureSqlDatabase_MeasuresOnlyItsOwnFiles()
    {
        var azure = ((IDatabaseConnector)new AzureSqlConnector(TimeProvider.System)).Monitoring!.BuildMetricsCommand().Text;
        var server = new SqlServerConnector(TimeProvider.System).Monitoring!.BuildMetricsCommand().Text;

        Assert.Contains("FROM sys.database_files", azure, StringComparison.Ordinal);
        Assert.DoesNotContain("sys.master_files", azure, StringComparison.Ordinal);
        Assert.Contains("FROM sys.master_files", server, StringComparison.Ordinal);
    }

    [Fact]
    public void SingleStore_DoesNotClaimWhatItCannotEnforce()
    {
        var manifest = Manifest(new SingleStoreConnector(TimeProvider.System));

        Assert.Equal(CapabilityState.Partial, State(manifest, CapabilityKeys.SchemaRead));
        Assert.Equal(CapabilityState.Partial, State(manifest, CapabilityKeys.SchemaSync));
        Assert.Equal(CapabilityState.Complete, State(Manifest(new AuroraMySqlConnector(TimeProvider.System)), CapabilityKeys.SchemaSync));
    }
}
