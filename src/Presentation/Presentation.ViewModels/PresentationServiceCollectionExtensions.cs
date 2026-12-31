using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Presentation.ViewModels.History;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>Registers the view models.</summary>
public static class PresentationServiceCollectionExtensions
{
    /// <summary>Adds the shell, pages and the use case runner.</summary>
    public static IServiceCollection AddMdaPresentation(this IServiceCollection services, AppInfo appInfo)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(appInfo);

        services.AddSingleton(appInfo);
        services.AddSingleton<IUseCaseRunner, ScopedUseCaseRunner>();
        services.AddSingleton<WorkspaceHost>();
        services.AddSingleton<Snippets.SnippetLibrary>();
        services.AddSingleton<ConnectionsViewModel>();
        services.AddSingleton<ConnectViewModel>();
        services.AddSingleton<Infrastructure.ShortcutMap>();
        services.AddSingleton<QueryHistoryViewModel>();
        services.AddSingleton<Audit.AuditViewModel>();
        services.AddSingleton<Model.ModelViewModel>();
        services.AddSingleton<Compare.CompareViewModel>();
        services.AddSingleton<Transfer.TransferViewModel>();
        services.AddSingleton<MonitorViewModel>();
        services.AddSingleton<DebugViewModel>();
        services.AddSingleton<MetricsViewModel>();
        services.AddSingleton<QueriesViewModel>();
        services.AddSingleton<AlertsViewModel>();
        services.AddSingleton<BackupViewModel>();
        services.AddSingleton<AiViewModel>();
        services.AddSingleton<Search.SearchViewModel>();
        services.AddSingleton<Git.GitViewModel>();
        services.AddSingleton<GitHosting.GitHubViewModel>();
        services.AddSingleton<UpdatesViewModel>();
        services.AddSingleton<PreferencesViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<Projects.ProjectPanelViewModel>();
        services.AddSingleton<ShellViewModel>();
        return services;
    }
}
