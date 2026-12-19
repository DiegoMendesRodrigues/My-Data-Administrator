using System.Reflection;
using MyDataAdministrator.Application;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Logging;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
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
    public static readonly Assembly ResourcesAssembly = typeof(Strings).Assembly;
    public static readonly Assembly ViewModelsAssembly = typeof(ShellViewModel).Assembly;
    public static readonly Assembly ControlsAssembly = typeof(MainWindow).Assembly;
    public static readonly Assembly DesktopAssembly = Assembly.Load("MyDataAdministrator");

    /// <summary>Domain and application layers: no UI, persistence technology or drivers.</summary>
    public static IEnumerable<Assembly> Core =>
        [PrimitivesAssembly, DomainAssembly, SecurityAbstractionsAssembly, ApplicationAbstractionsAssembly, ApplicationAssembly];

    public static IEnumerable<Assembly> All =>
        [
            .. Core, PersistenceAssembly, LoggingAssembly, ResourcesAssembly, ViewModelsAssembly, ControlsAssembly,
            DesktopAssembly,
        ];

    public static string Name(Assembly assembly) => assembly.GetName().Name!;
}
