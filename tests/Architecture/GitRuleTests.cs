using NetArchTest.Rules;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>Who may start a program (ADR-MDA-086): a new use of processes needs a decision.</summary>
public sealed class GitRuleTests
{
    [Fact]
    public void GitClient_StartsNoProcessByItself()
    {
        var result = Types.InAssembly(GitAssembly).ShouldNot().HaveDependencyOn("System.Diagnostics.Process").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ApplicationAndScreens_StartNoGitProgram()
    {
        var result = Types.InAssemblies([ApplicationAssembly, ApplicationAbstractionsAssembly, ViewModelsAssembly])
            .ShouldNot().HaveDependencyOn("System.Diagnostics.ProcessStartInfo").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }
}
