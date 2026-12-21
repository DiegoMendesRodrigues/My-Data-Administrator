using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Audit;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.History;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Model;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Transfer;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>Main window: navigation list on the left, current page on the right.</summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    /// <summary>Creates the shell with its pages, starting on the home page.</summary>
    public ShellViewModel(HomeViewModel home, ConnectionsViewModel connections, QueryHistoryViewModel history, AuditViewModel audit, ModelViewModel model, CompareViewModel compare, TransferViewModel transfer, AboutViewModel about, WorkspaceHost workspaces)
    {
        ArgumentNullException.ThrowIfNull(workspaces);
        Pages = new ReadOnlyCollection<PageViewModel>([home, connections, history, audit, model, compare, transfer, about]);
        NavigationItems = [.. Pages];
        _currentPage = home;
        _connections = connections;

        workspaces.Opened += (_, workspace) =>
        {
            NavigationItems.Add(workspace);
            CurrentPage = workspace;
        };
        workspaces.Activated += (_, workspace) => CurrentPage = workspace;
        workspaces.Closed += (_, workspace) =>
        {
            if (CurrentPage == workspace)
            {
                CurrentPage = _connections;
            }

            NavigationItems.Remove(workspace);
        };
    }

    private readonly ConnectionsViewModel _connections;

    /// <summary>Window title.</summary>
    public string Title => Strings.AppTitle;

    /// <summary>Pages available in the navigation list.</summary>
    public ReadOnlyCollection<PageViewModel> Pages { get; }

    /// <summary>Fixed pages followed by the open session workspaces.</summary>
    public ObservableCollection<PageViewModel> NavigationItems { get; }

    /// <summary>The page shown in the content area.</summary>
    [ObservableProperty]
    private PageViewModel _currentPage;

    /// <summary>Task of the last navigation, observable by tests.</summary>
    public Task LastNavigation { get; private set; } = Task.CompletedTask;

    partial void OnCurrentPageChanged(PageViewModel value) => LastNavigation = value.OnNavigatedToAsync();
}
