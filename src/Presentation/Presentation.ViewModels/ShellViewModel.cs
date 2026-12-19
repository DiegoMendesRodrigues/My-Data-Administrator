using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>Main window: navigation list on the left, current page on the right.</summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    /// <summary>Creates the shell with its pages, starting on the home page.</summary>
    public ShellViewModel(HomeViewModel home, ConnectionsViewModel connections, AboutViewModel about)
    {
        Pages = [home, connections, about];
        _currentPage = home;
    }

    /// <summary>Window title.</summary>
    public string Title => Strings.AppTitle;

    /// <summary>Pages available in the navigation list.</summary>
    public ReadOnlyCollection<PageViewModel> Pages { get; }

    /// <summary>The page shown in the content area.</summary>
    [ObservableProperty]
    private PageViewModel _currentPage;

    /// <summary>Task of the last navigation, observable by tests.</summary>
    public Task LastNavigation { get; private set; } = Task.CompletedTask;

    partial void OnCurrentPageChanged(PageViewModel value) => LastNavigation = value.OnNavigatedToAsync();
}
