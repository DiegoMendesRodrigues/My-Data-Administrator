using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Open session workspaces, shared by the connections page (which opens them) and the shell (which shows them).</summary>
public sealed class WorkspaceHost
{
    /// <summary>Open workspaces, in opening order.</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Workspaces { get; } = [];

    // What was last typed in the fields of scripts, per connection; it dies with the application (ADR-MDA-067).
    private readonly Dictionary<Guid, Dictionary<string, ScriptValue>> _scriptValues = [];

    internal Dictionary<string, ScriptValue> ScriptValues(Guid connectionId) =>
        _scriptValues.TryGetValue(connectionId, out var values) ? values : _scriptValues[connectionId] = new(StringComparer.Ordinal);

    // The plan each connection keeps to compare with the next one (ADR-MDA-066).
    private readonly Dictionary<Guid, PlanShelf> _planShelves = [];

    internal PlanShelf PlanShelf(Guid connectionId) =>
        _planShelves.TryGetValue(connectionId, out var shelf) ? shelf : _planShelves[connectionId] = new PlanShelf();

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

    /// <summary>Adds a workspace and, unless <paramref name="activate"/> is false, shows it.</summary>
    public void Open(SessionWorkspaceViewModel workspace, bool activate = true)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        Workspaces.Add(workspace);
        Renumber(workspace.Profile.Id, workspace.OpenedDatabase);
        Opened?.Invoke(this, workspace);
        if (activate)
        {
            Activated?.Invoke(this, workspace);
        }
    }

    /// <summary>Removes a workspace.</summary>
    public void Close(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (Workspaces.Remove(workspace))
        {
            Renumber(workspace.Profile.Id, workspace.OpenedDatabase);
            Closed?.Invoke(this, workspace);
        }
    }

    /// <summary>Opens a session of a saved connection without showing it; the shell sets it.</summary>
    public Func<ConnectionProfileDto, string?, Task<Result<SessionWorkspaceViewModel>>>? Opener { get; set; }

    /// <summary>Whether the workspace is still here and nobody asked to close its session.</summary>
    public bool IsUsable(SessionWorkspaceViewModel? workspace) => workspace is { IsClosing: false } && Workspaces.Contains(workspace);

    /// <summary>Whether the connection has an open session.</summary>
    public bool IsOpen(Guid connectionId) => Workspaces.Any(w => w.Profile.Id == connectionId);

    /// <summary>
    /// The oldest open session of a connection in a database, if any; a null <paramref name="database"/> is the
    /// connection's own (ADR-MDA-072).
    /// </summary>
    public SessionWorkspaceViewModel? FirstOf(Guid connectionId, string? database = null) =>
        Workspaces.FirstOrDefault(w => w.Profile.Id == connectionId && w.OpenedDatabase == database);

    // Sessions of one connection read "Name (1)", "Name (2)"...; a lone session keeps the plain name.
    private void Renumber(Guid connectionId, string? database)
    {
        var same = Workspaces.Where(w => w.Profile.Id == connectionId && w.OpenedDatabase == database).ToList();
        for (var i = 0; i < same.Count; i++)
        {
            same[i].SetOrdinal(same.Count > 1 ? i + 1 : null);
        }
    }
}
