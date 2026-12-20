using System.Collections.ObjectModel;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Open session workspaces, shared by the connections page (which opens them) and the shell (which shows them).</summary>
public sealed class WorkspaceHost
{
    /// <summary>Open workspaces, in opening order.</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Workspaces { get; } = [];

    /// <summary>Raised when a workspace opens; the shell shows it.</summary>
    public event EventHandler<SessionWorkspaceViewModel>? Opened;

    /// <summary>Raised when a workspace closes.</summary>
    public event EventHandler<SessionWorkspaceViewModel>? Closed;

    /// <summary>Raised when an open workspace should be shown (e.g. after the history adds a command to it).</summary>
    public event EventHandler<SessionWorkspaceViewModel>? Activated;

    /// <summary>Shows an open workspace.</summary>
    public void Activate(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (Workspaces.Contains(workspace))
        {
            Activated?.Invoke(this, workspace);
        }
    }

    /// <summary>Adds and shows a workspace.</summary>
    public void Open(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        Workspaces.Add(workspace);
        Opened?.Invoke(this, workspace);
    }

    /// <summary>Removes a workspace.</summary>
    public void Close(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (Workspaces.Remove(workspace))
        {
            Closed?.Invoke(this, workspace);
        }
    }
}
