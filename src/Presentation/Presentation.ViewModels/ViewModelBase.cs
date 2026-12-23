using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>Base class of every view model.</summary>
public abstract class ViewModelBase : ObservableObject;

/// <summary>A page shown in the main window's content area.</summary>
public abstract class PageViewModel : ViewModelBase
{
    /// <summary>Connector of an open connection; its tab gets the logo of that database.</summary>
    public virtual string? IconConnectorId => null;

    /// <summary>Title shown in navigation and in the page header.</summary>
    public abstract string Title { get; }

    /// <summary>Whether the user clicked or typed in the page since its tab opened. An unused tab closes when another opens.</summary>
    public bool WasUsed { get; set; }

    /// <summary>Called each time the page becomes the current page.</summary>
    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;

    /// <summary>
    /// Called when a session workspace closes, on every page. A page that remembers a workspace drops it here: otherwise its
    /// documents and results stay in memory and the page keeps pointing to a session that no longer exists.
    /// </summary>
    /// <param name="workspace">The workspace that closed.</param>
    public virtual void OnWorkspaceClosed(Workspaces.SessionWorkspaceViewModel workspace)
    {
    }
}
