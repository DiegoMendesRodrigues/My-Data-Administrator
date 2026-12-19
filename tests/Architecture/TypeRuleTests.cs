using NetArchTest.Rules;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>Type-level rules and conventions (DADS §2.1, EAS §20).</summary>
public sealed class TypeRuleTests
{
    private static readonly string[] OuterLayers =
    [
        "MyDataAdministrator.Application", "MyDataAdministrator.Infrastructure", "MyDataAdministrator.Engines",
        "MyDataAdministrator.Connectors", "MyDataAdministrator.Presentation", "MyDataAdministrator.Desktop",
        "MyDataAdministrator.Security",
    ];

    [Fact]
    public void Domain_DoesNotDependOnOuterLayers()
    {
        var result = Types.InAssembly(DomainAssembly).ShouldNot().HaveDependencyOnAny(OuterLayers).GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Abstractions_DoNotDependOnImplementations()
    {
        var result = Types.InAssemblies([SecurityAbstractionsAssembly, ApplicationAbstractionsAssembly])
            .ShouldNot()
            .HaveDependencyOnAny(
                "MyDataAdministrator.Infrastructure", "MyDataAdministrator.Engines", "MyDataAdministrator.Connectors",
                "MyDataAdministrator.Presentation", "MyDataAdministrator.Desktop")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Application_DoesNotDependOnPresentationOrInfrastructure()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "MyDataAdministrator.Infrastructure", "MyDataAdministrator.Connectors",
                "MyDataAdministrator.Presentation", "MyDataAdministrator.Desktop", "Avalonia", "System.Data")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void UseCaseImplementations_AreInternalAndSealed()
    {
        var useCases = Types.InAssembly(ApplicationAssembly)
            .That().HaveNameEndingWith("UseCase", StringComparison.Ordinal)
            .And().AreClasses();

        var result = useCases.Should().NotBePublic().And().BeSealed().GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Persistence_DoesNotDependOnPresentation()
    {
        var result = Types.InAssembly(PersistenceAssembly)
            .ShouldNot()
            .HaveDependencyOnAny("MyDataAdministrator.Presentation", "MyDataAdministrator.Desktop", "Avalonia")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Interfaces_StartWithI()
    {
        var result = Types.InAssemblies(All).That().AreInterfaces()
            .Should().HaveNameStartingWith("I", StringComparison.Ordinal).GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void ApplicationContracts_AreSealedAndCarryNoDomainEntities()
    {
        var result = Types.InAssembly(ApplicationAbstractionsAssembly)
            .That().ResideInNamespaceStartingWith("MyDataAdministrator.Application.Contracts")
            .And().AreClasses()
            .Should().BeSealed()
            .And().NotHaveDependencyOn("MyDataAdministrator.Domain.Connections.ConnectionProfile")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Types_LiveUnderTheirAssemblyNamespaceRoot()
    {
        var offenders = All
            .SelectMany(a => a.GetTypes())
            .Where(t => !IsGenerated(t))
            .Where(t => t.Namespace is not null && !t.Namespace.StartsWith(Root + ".", StringComparison.Ordinal)
                && !t.Namespace.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)
                && !t.Namespace.StartsWith("CompiledAvaloniaXaml", StringComparison.Ordinal)
                && !t.Namespace.StartsWith("XamlGenerated", StringComparison.Ordinal)
                && !t.Namespace.StartsWith("Avalonia", StringComparison.Ordinal)
                && !t.Namespace.StartsWith("System", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToArray();

        Assert.Empty(offenders);
    }

    private static bool IsGenerated(Type type) =>
        type.IsDefined(typeof(System.CodeDom.Compiler.GeneratedCodeAttribute), inherit: false)
        || type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false)
        || (type.DeclaringType is not null && IsGenerated(type.DeclaringType));

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful ? string.Empty : "Violations: " + string.Join(", ", result.FailingTypeNames ?? []);
}
