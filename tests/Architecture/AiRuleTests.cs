using System.Reflection;
using NetArchTest.Rules;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>
/// The AI only exchanges text (RF-MDA-064, CA-MDA-014, ADR-MDA-048): neither its engine, its use cases nor its page can
/// reach anything that runs a command, reads rows or holds a connection.
/// </summary>
public sealed class AiRuleTests
{
    private const string Ports = "MyDataAdministrator.Application.Abstractions.";

    private static readonly string[] Forbidden =
    [
        Ports + "Connectors.IObjectSearchProvider", Ports + "UseCases.ISearchDataUseCase", Ports + "UseCases.ISearchObjectsUseCase",
        Ports + "Connectors.IQueryExecutor", Ports + "Connectors.IStreamingQueryExecutor", Ports + "Connectors.IDataEditProvider",
        Ports + "Connectors.IAdminActionProvider", Ports + "Connectors.IBackupProvider", Ports + "Connectors.IMonitoringProvider",
        Ports + "Connectors.IDatabaseConnector", Ports + "Connectors.IDatabaseSession", Ports + "Sessions.ISessionManager",
        Ports + "UseCases.IReprojectShapesUseCase", Ports + "UseCases.IExecuteQueryUseCase", Ports + "UseCases.IBrowseTableDataUseCase", Ports + "UseCases.IExportDataUseCase",
        Ports + "UseCases.IApplyDataChangesUseCase", Ports + "UseCases.IImportDataUseCase", Ports + "UseCases.ITransferTableUseCase", Ports + "UseCases.IBatchTransferUseCase", Ports + "UseCases.ICopyDatabaseUseCase",
        Ports + "UseCases.ICompareTableDataUseCase", Ports + "UseCases.ISyncTableDataUseCase",
        Ports + "UseCases.IPreviewGeneratedDataUseCase", Ports + "UseCases.IGenerateDataUseCase",
        Ports + "UseCases.IAggregateDataUseCase", Ports + "Aggregation.IRowAggregatorFactory",
        Ports + "UseCases.IExecuteSyncUseCase", Ports + "UseCases.IExecuteAdminActionUseCase", Ports + "UseCases.IBackupUseCases",
        Ports + "Connectors.IDocumentEditProvider", Ports + "Connectors.IKeyValueEditProvider",
        Ports + "UseCases.IOpenDocumentUseCase", Ports + "UseCases.IPreviewDocumentChangeUseCase", Ports + "UseCases.IApplyDocumentChangeUseCase",
        Ports + "UseCases.IOpenKeyUseCase", Ports + "UseCases.IPreviewKeyChangeUseCase", Ports + "UseCases.IApplyKeyChangeUseCase",
        "MyDataAdministrator.Domain.Connections.ConnectionProfile",

        // Nor the files and the history of projects (ADR-MDA-087).
        Ports + "Git.IGitClient", Ports + "Projects.IProjectFileStore", Ports + "UseCases.IProjectFileUseCases",
        Ports + "UseCases.IGitRepositoryUseCases", Ports + "UseCases.IGitSyncUseCase", Ports + "UseCases.IGitCommitUseCase",

        // Nor the accounts and repositories of GitHub (ADR-MDA-105).
        Ports + "GitHosting.IGitHostingClient", Ports + "UseCases.IGitHostAccountUseCases", Ports + "UseCases.IHostedRepositoryUseCases",

        // Nor the tunnels of the connections (ADR-MDA-088).
        Ports + "Networking.ITunnelFactory", Ports + "Networking.IConnectionTransport",

        // Nothing in the AI code logs: prompts, answers and keys cannot reach a log file from there.
        "Microsoft.Extensions.Logging",
    ];

    // The assistant panel sees the editor through IAiEditorContext only, never the workspace that can execute.
    private const string Workspace = "MyDataAdministrator.Presentation.ViewModels.Workspaces.SessionWorkspaceViewModel";

    public static TheoryData<string, string> AiCode => new()
    {
        { Name(AiEngineAssembly), "MyDataAdministrator.Engines.Ai" },
        { Name(ApplicationAssembly), "MyDataAdministrator.Application.Ai" },
        { Name(ViewModelsAssembly), "MyDataAdministrator.Presentation.ViewModels.Pages.Ai" },
        { Name(ViewModelsAssembly), "MyDataAdministrator.Presentation.ViewModels.Assistant" },
    };

    [Theory]
    [MemberData(nameof(AiCode))]
    public void AiCode_CannotReachExecutorsRowsOrConnections(string assembly, string prefix)
    {
        var types = Types.InAssembly(All.Single(a => Name(a) == assembly)).That().HaveNameStartingWith(string.Empty).And().ResideInNamespaceStartingWith(
            prefix.EndsWith(".Ai", StringComparison.Ordinal) && prefix.Contains(".Pages.", StringComparison.Ordinal) ? "MyDataAdministrator.Presentation.ViewModels.Pages" : prefix);
        var subject = prefix.Contains(".Pages.", StringComparison.Ordinal) ? types.And().HaveNameStartingWith("Ai") : types;

        // A renamed namespace must not turn the rule into one that checks nothing.
        Assert.NotEmpty(subject.GetTypes());
        var result = subject.ShouldNot().HaveDependencyOnAny(prefix.EndsWith("Assistant", StringComparison.Ordinal) ? [.. Forbidden, Workspace] : Forbidden).GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void TheForbiddenNamesExist()
    {
        // A renamed port must not turn the rule above into one that checks nothing.
        var all = new Assembly[] { ApplicationAbstractionsAssembly, DomainAssembly };
        Assert.All(Forbidden.Where(f => f.StartsWith("MyDataAdministrator.", StringComparison.Ordinal)), name => Assert.Contains(all, a => a.GetType(name) is not null));
    }
}
