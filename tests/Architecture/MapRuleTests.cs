using NetArchTest.Rules;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>The map works offline (RF-MDA-038, ADR-MDA-079): nothing of it can reach the network.</summary>
public sealed class MapRuleTests
{
    public static TheoryData<string, string> MapCode => new()
    {
        { Name(ApplicationAbstractionsAssembly), "MyDataAdministrator.Application.Abstractions.Spatial" },
        { Name(ViewModelsAssembly), "MyDataAdministrator.Presentation.ViewModels.Map" },
        { Name(ControlsAssembly), "MyDataAdministrator.Presentation.Controls.Map" },
        { Name(ControlsAssembly), "MyDataAdministrator.Presentation.Controls.Diagram" },
    };

    [Theory]
    [MemberData(nameof(MapCode))]
    public void MapCode_DoesNotUseTheNetwork(string assembly, string prefix)
    {
        var types = Types.InAssembly(All.Single(a => Name(a) == assembly)).That().ResideInNamespaceStartingWith(prefix);

        // A renamed namespace must not turn the rule into one that checks nothing.
        Assert.NotEmpty(types.GetTypes());
        var result = types.ShouldNot().HaveDependencyOnAny("System.Net", "Avalonia.Controls.WebView", "System.Diagnostics.Process").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }
}
