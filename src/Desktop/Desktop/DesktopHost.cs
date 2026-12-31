using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Connectors.Db2;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Connectors.DynamoDb;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Odbc;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.Connectors.SqlServer;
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
using MyDataAdministrator.Infrastructure.Projects;
using MyDataAdministrator.Infrastructure.Security.Linux;
using MyDataAdministrator.Infrastructure.Security.Windows;
using MyDataAdministrator.Presentation.Controls.Diagram;
using MyDataAdministrator.Presentation.Controls.Editor;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Security;
using Serilog;

namespace MyDataAdministrator.Desktop;

/// <summary>Composition root (DADS §13.3): the single host of the application.</summary>
internal static class DesktopHost
{
    /// <summary>Builds the host. Serilog must already be configured in <see cref="Log.Logger"/>.</summary>
    /// <remarks>Tests replace ports through <paramref name="configure"/>, which runs after every registration.</remarks>
    public static IHost Build(string[] args, AppPaths paths, Action<IServiceCollection>? configure = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = "MyDataAdministrator",
        });

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: false);

        // Every registration is validated when the container is built, so a missing port fails at
        // startup instead of on first use.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        }));

        builder.Services.AddSingleton<ISensitiveDataRedactor, SensitiveDataRedactor>();
        builder.Services.AddMdaApplication();
        builder.Services.AddMdaPersistence(new LocalStorageOptions(paths.DatabasePath));
        AddSecretStore(builder.Services);
        builder.Services.AddSingleton<LocalDatabaseProtection>();
        builder.Services.AddSingleton<IDatabaseProtectionStatus, DatabaseProtectionStatus>();
        builder.Services.AddMdaConnectivity();
        builder.Services.AddMdaSql();
        builder.Services.AddMdaSecurity();
        builder.Services.AddMdaImportExport();
        builder.Services.AddMdaModeling();
        builder.Services.AddMdaAi();
        builder.Services.AddMdaMigration();
        builder.Services.AddMdaData();
        builder.Services.AddMdaDataGeneration();
        builder.Services.AddMdaSqliteConnector();
        builder.Services.AddMdaPostgreSqlConnector();
        builder.Services.AddMdaSqlServerConnector();
        builder.Services.AddMdaMySqlConnectors();
        builder.Services.AddMdaManagedPostgreSqlConnectors();
        builder.Services.AddMdaManagedSqlServerConnectors();
        builder.Services.AddMdaManagedMySqlConnectors();
        builder.Services.AddMdaAwsIdentity();
        builder.Services.AddMdaAzureIdentity();
        builder.Services.AddMdaGoogleIdentity();
        builder.Services.AddMdaDuckDbConnector();
        builder.Services.AddMdaOracleConnector();
        builder.Services.AddMdaFirebirdConnector();
        builder.Services.AddMdaDb2Connector();
        builder.Services.AddMdaOdbcConnector();
        builder.Services.AddMdaCassandraConnector();
        builder.Services.AddMdaCouchDbConnector();
        builder.Services.AddMdaCouchbaseConnector();
        builder.Services.AddMdaCosmosDbConnector();
        builder.Services.AddMdaDynamoDbConnector();
        builder.Services.AddMdaMongoDbConnector();
        builder.Services.AddMdaRedisConnector();
        builder.Services.AddMdaPresentation(new AppInfo(ProductVersion()));
        builder.Services.AddSingleton<IFileDialogService, AvaloniaFileDialogService>();
        builder.Services.AddSingleton<IDataLocationService>(
            new DataLocation(AppPaths.DefaultDirectory(), paths.DataDirectory, AppPaths.IsOverridden));
        builder.Services.AddSingleton<IScriptFileService, AvaloniaScriptFileService>();
        builder.Services.AddSingleton<IPathPickerService, AvaloniaPathPickerService>();
        builder.Services.AddMdaExternalTools(Path.Combine(paths.DataDirectory, "tmp"), Path.Combine(paths.DataDirectory, "tools"));
        builder.Services.AddMdaProjects(paths.DataDirectory);
        builder.Services.AddMdaGit();
        builder.Services.AddMdaGitHosting();
        builder.Services.AddMdaNetworking();
        builder.Services.AddSingleton<IModelFileService, AvaloniaModelFileService>();
        builder.Services.AddSingleton<IDiagramImageRenderer, AvaloniaDiagramImageRenderer>();
        builder.Services.AddSingleton<IEditorDocumentFactory, AvaloniaEditDocumentFactory>();

        configure?.Invoke(builder.Services);
        return builder.Build();
    }

    /// <summary>Picks the operating-system secret store (ADR-MDA-003). There is no file fallback.</summary>
    internal static void AddSecretStore(IServiceCollection services)
    {
        if (OperatingSystem.IsWindows())
        {
            services.AddMdaWindowsSecretStore();
        }
        else if (OperatingSystem.IsLinux())
        {
            services.AddMdaLinuxSecretStore();
        }
        else
        {
            services.AddSingleton<ISecretStore, UnavailableSecretStore>();
        }
    }

    internal static string ProductVersion()
    {
        var version = typeof(DesktopHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
