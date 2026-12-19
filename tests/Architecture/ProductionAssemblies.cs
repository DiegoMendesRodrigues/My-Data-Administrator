using System.Reflection;
using MyDataAdministrator.Application;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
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

    public static IEnumerable<Assembly> All =>
        [PrimitivesAssembly, DomainAssembly, SecurityAbstractionsAssembly, ApplicationAbstractionsAssembly, ApplicationAssembly];

    public static string Name(Assembly assembly) => assembly.GetName().Name!;
}
