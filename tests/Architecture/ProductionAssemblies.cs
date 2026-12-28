using System.Reflection;
using MyDataAdministrator.Application;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Connectors.Db2;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Connectors.DynamoDb;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Odbc;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Engines.Ai;
using MyDataAdministrator.Engines.Connectivity;
using MyDataAdministrator.Engines.Data;
using MyDataAdministrator.Engines.DataGeneration;
using MyDataAdministrator.Engines.ImportExport;
using MyDataAdministrator.Engines.Migration;
using MyDataAdministrator.Engines.Modeling;
using MyDataAdministrator.Engines.Security;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.Infrastructure.Cloud.Aws;
using MyDataAdministrator.Infrastructure.Cloud.Azure;
using MyDataAdministrator.Infrastructure.Cloud.Google;
using MyDataAdministrator.Infrastructure.ExternalTools;
using MyDataAdministrator.Infrastructure.Git;
using MyDataAdministrator.Infrastructure.GitHosting;
using MyDataAdministrator.Infrastructure.Logging;
using MyDataAdministrator.Infrastructure.Networking;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Infrastructure.Processes;
using MyDataAdministrator.Infrastructure.Projects;
using MyDataAdministrator.Infrastructure.Security.Linux;
using MyDataAdministrator.Infrastructure.Security.Windows;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>Production assemblies under test. Add each new project here when it is created.</summary>
internal static class ProductionAssemblies
{
    public const string Root = "MyDataAdministrator";

    public static readonly Assembly PrimitivesAssembly = typeof(Result<>).Assembly;
    public static readonly Assembly DomainAssembly = typeof(ConnectionProfile).Assembly;
    public static readonly Assembly SecurityAbstractionsAssembly = typeof(ISecretStore).Assembly;
    public static readonly Assembly ApplicationAbstractionsAssembly = typeof(IDatabaseConnector).Assembly;
    public static readonly Assembly ApplicationAssembly = typeof(ApplicationServiceCollectionExtensions).Assembly;
    public static readonly Assembly PersistenceAssembly = typeof(MdaDbContext).Assembly;
    public static readonly Assembly LoggingAssembly = typeof(MdaLogging).Assembly;
    public static readonly Assembly SecurityWindowsAssembly = typeof(WindowsSecurityServiceCollectionExtensions).Assembly;
    public static readonly Assembly SecurityLinuxAssembly = typeof(LinuxSecurityServiceCollectionExtensions).Assembly;
    public static readonly Assembly ExternalToolsAssembly = typeof(ExternalToolsServiceCollectionExtensions).Assembly;
    public static readonly Assembly ProcessesAssembly = typeof(BoundedProcess).Assembly;
    public static readonly Assembly ProjectsAssembly = typeof(ProjectsServiceCollectionExtensions).Assembly;
    public static readonly Assembly GitAssembly = typeof(GitServiceCollectionExtensions).Assembly;
    public static readonly Assembly NetworkingAssembly = typeof(NetworkingServiceCollectionExtensions).Assembly;

    public static readonly Assembly GitHostingAssembly = typeof(GitHostingServiceCollectionExtensions).Assembly;
    public static readonly Assembly CloudAwsAssembly = typeof(AwsIdentityServiceCollectionExtensions).Assembly;
    public static readonly Assembly CloudAzureAssembly = typeof(AzureIdentityServiceCollectionExtensions).Assembly;
    public static readonly Assembly CloudGoogleAssembly = typeof(GoogleIdentityServiceCollectionExtensions).Assembly;
    public static readonly Assembly ConnectivityAssembly = typeof(ConnectorRegistry).Assembly;
    public static readonly Assembly SqlEngineAssembly = typeof(SqlServiceCollectionExtensions).Assembly;
    public static readonly Assembly SecurityEngineAssembly = typeof(SecurityServiceCollectionExtensions).Assembly;
    public static readonly Assembly ImportExportEngineAssembly = typeof(ImportExportServiceCollectionExtensions).Assembly;
    public static readonly Assembly ModelingEngineAssembly = typeof(ModelingServiceCollectionExtensions).Assembly;

    /// <summary>AI provider adapters.</summary>
    public static readonly Assembly AiEngineAssembly = typeof(AiServiceCollectionExtensions).Assembly;

    /// <summary>Schema comparison engine.</summary>
    public static readonly Assembly DataEngineAssembly = typeof(DataServiceCollectionExtensions).Assembly;

    /// <summary>Fictitious data generator.</summary>
    public static readonly Assembly DataGenerationEngineAssembly = typeof(DataGenerationServiceCollectionExtensions).Assembly;

    /// <summary>Migration engine.</summary>
    public static readonly Assembly MigrationEngineAssembly = typeof(MigrationServiceCollectionExtensions).Assembly;
    public static readonly Assembly SqliteConnectorAssembly = typeof(SqliteConnector).Assembly;

    /// <summary>Shared by the read-only connectors that are not relational.</summary>
    public static readonly Assembly ConnectorsCommonAssembly = typeof(UnsupportedWriteProviders).Assembly;
    public static readonly Assembly RelationalCommonAssembly = typeof(AdoNetProvider).Assembly;
    public static readonly Assembly PostgreSqlConnectorAssembly = typeof(PostgreSqlConnector).Assembly;
    public static readonly Assembly SqlServerConnectorAssembly = typeof(SqlServerConnector).Assembly;
    public static readonly Assembly MySqlConnectorAssembly = typeof(MySqlFamilyConnector).Assembly;
    public static readonly Assembly OracleConnectorAssembly = typeof(OracleConnector).Assembly;
    public static readonly Assembly FirebirdConnectorAssembly = typeof(FirebirdConnector).Assembly;
    public static readonly Assembly Db2ConnectorAssembly = typeof(Db2Connector).Assembly;
    public static readonly Assembly OdbcConnectorAssembly = typeof(OdbcConnector).Assembly;

    /// <summary>Remote ADO.NET provider and helper server (ADR-MDA-039).</summary>
    public static readonly Assembly IsolationAssembly = typeof(RemoteDbConnection).Assembly;
    public static readonly Assembly CouchDbConnectorAssembly = typeof(CouchDbConnector).Assembly;
    public static readonly Assembly CouchbaseConnectorAssembly = typeof(CouchbaseConnector).Assembly;
    public static readonly Assembly CosmosDbConnectorAssembly = typeof(CosmosDbConnector).Assembly;
    public static readonly Assembly DynamoDbConnectorAssembly = typeof(DynamoDbConnector).Assembly;
    public static readonly Assembly CassandraConnectorAssembly = typeof(CassandraConnector).Assembly;
    public static readonly Assembly DuckDbConnectorAssembly = typeof(DuckDbConnector).Assembly;
    public static readonly Assembly MongoDbConnectorAssembly = typeof(MongoDbConnector).Assembly;
    public static readonly Assembly RedisConnectorAssembly = typeof(RedisConnector).Assembly;
    public static readonly Assembly ResourcesAssembly = typeof(Strings).Assembly;
    public static readonly Assembly ViewModelsAssembly = typeof(ShellViewModel).Assembly;
    public static readonly Assembly ControlsAssembly = typeof(MainWindow).Assembly;
    public static readonly Assembly DesktopAssembly = Assembly.Load("MyDataAdministrator");

    /// <summary>Domain and application layers: no UI, persistence technology or drivers.</summary>
    public static IEnumerable<Assembly> Core =>
        [PrimitivesAssembly, DomainAssembly, SecurityAbstractionsAssembly, ApplicationAbstractionsAssembly, ApplicationAssembly];

    public static IEnumerable<Assembly> All =>
        [
            .. Core, PersistenceAssembly, LoggingAssembly, SecurityWindowsAssembly, SecurityLinuxAssembly, ExternalToolsAssembly, ProcessesAssembly, ProjectsAssembly, GitAssembly, GitHostingAssembly, NetworkingAssembly, CloudAwsAssembly, CloudAzureAssembly,
            CloudGoogleAssembly, ConnectivityAssembly,
            SqlEngineAssembly, SecurityEngineAssembly, ImportExportEngineAssembly, ModelingEngineAssembly, MigrationEngineAssembly, DataGenerationEngineAssembly, DataEngineAssembly, AiEngineAssembly,
            SqliteConnectorAssembly, ConnectorsCommonAssembly, RelationalCommonAssembly, IsolationAssembly, PostgreSqlConnectorAssembly, SqlServerConnectorAssembly,
            MySqlConnectorAssembly, OracleConnectorAssembly, FirebirdConnectorAssembly, Db2ConnectorAssembly, OdbcConnectorAssembly, CouchDbConnectorAssembly, CouchbaseConnectorAssembly, CosmosDbConnectorAssembly, DynamoDbConnectorAssembly, CassandraConnectorAssembly, DuckDbConnectorAssembly, MongoDbConnectorAssembly, RedisConnectorAssembly, ResourcesAssembly, ViewModelsAssembly, ControlsAssembly, DesktopAssembly,
        ];

    /// <summary>Official connectors.</summary>
    public static IEnumerable<Assembly> ConnectorAssemblies => [OdbcConnectorAssembly, SqliteConnectorAssembly, PostgreSqlConnectorAssembly, SqlServerConnectorAssembly, MySqlConnectorAssembly, OracleConnectorAssembly, FirebirdConnectorAssembly, Db2ConnectorAssembly, CouchDbConnectorAssembly, CouchbaseConnectorAssembly, CosmosDbConnectorAssembly, DynamoDbConnectorAssembly, CassandraConnectorAssembly, DuckDbConnectorAssembly, MongoDbConnectorAssembly, RedisConnectorAssembly];

    /// <summary>Libraries shared by connectors; not connectors themselves.</summary>
    public static IEnumerable<Assembly> ConnectorLibraries => [ConnectorsCommonAssembly, RelationalCommonAssembly, IsolationAssembly];

    public static string Name(Assembly assembly) => assembly.GetName().Name!;
}
