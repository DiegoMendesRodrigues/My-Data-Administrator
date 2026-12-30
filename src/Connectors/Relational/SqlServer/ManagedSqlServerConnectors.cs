using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>Azure SQL Database (ADR-MDA-030): one connection sees one database; there is no <c>USE</c> across databases.</summary>
public sealed class AzureSqlConnector(TimeProvider timeProvider) : SqlServerConnector(Id, "Azure SQL Database", timeProvider, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)], ["tenant"])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "azure-sql";

    /// <inheritdoc />
    public override IMonitoringProvider? Monitoring { get; } = new RelationalMonitoringProvider(MonitorFlavor.SqlServer, singleDatabase: true);

    /// <summary>None: Azure SQL Database has no <c>BACKUP</c> or <c>RESTORE</c>; the service keeps its own backups.</summary>
    public override IBackupProvider? Backup => null;

    /// <summary>Without the folders that need the other databases of a server.</summary>
    public override ICatalogProvider? Catalog => (base.Catalog as RelationalCatalogProvider)?.Without(
        CatalogFolderKind.ServerJobs, CatalogFolderKind.LinkedServers, CatalogFolderKind.Publications, CatalogFolderKind.Subscriptions);

    /// <summary>Contained users and database roles only: the logins live in <c>master</c>.</summary>
    public override IAccessControlProvider? AccessControl { get; } = new SqlServerAccessControl(contained: true);

    /// <summary>No aggregate functions: Azure SQL Database has no CLR.</summary>
    public override IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions,
            SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes,
            SchemaFolder.Synonyms, SchemaFolder.Triggers,
        ];

    private protected override CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) =>
        CapabilityAdjustments.Replace(
            capabilities,
            new CapabilityDescriptor(CapabilityKeys.AccessRead, CapabilityState.Partial, "Users and roles of the database only, with contained users; not verified against Azure SQL Database."),
            new CapabilityDescriptor(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Partial, "Users and roles of the database only, with contained users; not verified against Azure SQL Database."),
            new CapabilityDescriptor(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Partial, "Users and roles of the database only, with contained users; not verified against Azure SQL Database."),
            new CapabilityDescriptor(CapabilityKeys.MetadataBrowse, CapabilityState.Partial,
                "Azure SQL Database exposes only the database of the connection: the explorer lists that database, never the others of the server."));
}

/// <summary>Azure SQL Managed Instance (ADR-MDA-030): the SQL Server engine with cross-database access, as in SQL Server.</summary>
public sealed class AzureSqlManagedInstanceConnector(TimeProvider timeProvider) : SqlServerConnector(Id, "Azure SQL Managed Instance", timeProvider, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)], ["tenant"])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "azure-sql-mi";

    /// <summary>None: the service backs up only to a URL and restores without options, not to a path of the server.</summary>
    public override IBackupProvider? Backup => null;
}

/// <summary>Google Cloud SQL for SQL Server (ADR-MDA-030): the SQL Server engine; user and password.</summary>
public sealed class CloudSqlSqlServerConnector(TimeProvider timeProvider) : SqlServerConnector(Id, "Google Cloud SQL for SQL Server", timeProvider)
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "cloudsql-sqlserver";
}

/// <summary>Registration of the managed SQL Server services.</summary>
public static class ManagedSqlServerServiceCollectionExtensions
{
    /// <summary>Registers the Azure SQL, Azure SQL Managed Instance and Cloud SQL for SQL Server connectors (stateless singletons).</summary>
    public static IServiceCollection AddMdaManagedSqlServerConnectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, AzureSqlConnector>();
        services.AddSingleton<IDatabaseConnector, AzureSqlManagedInstanceConnector>();
        return services.AddSingleton<IDatabaseConnector, CloudSqlSqlServerConnector>();
    }
}
