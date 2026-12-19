using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>Base class of every view model.</summary>
public abstract class ViewModelBase : ObservableObject;

/// <summary>A page shown in the main window's content area.</summary>
public abstract class PageViewModel : ViewModelBase
{
    /// <summary>Title shown in navigation and in the page header.</summary>
    public abstract string Title { get; }

    /// <summary>Called each time the page becomes the current page.</summary>
    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;
}
