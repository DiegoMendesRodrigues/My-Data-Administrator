using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>The "Segurança" folder of a connection (ADR-MDA-069): users and roles, read when first expanded.</summary>
public sealed class SecurityFolderViewModel : ExplorerItemViewModel
{
    private readonly Func<Task<Result<IReadOnlyList<PrincipalDto>>>> _read;

    internal SecurityFolderViewModel(SessionWorkspaceViewModel workspace, Func<Task<Result<IReadOnlyList<PrincipalDto>>>> read)
    {
        Workspace = workspace;
        _read = read;
        Users = new PrincipalFolderViewModel(this, Strings.SecurityUsers, isRoles: false);
        Roles = new PrincipalFolderViewModel(this, Strings.SecurityRoles, isRoles: true);
        Users.Items.Add(new ExplorerLeafViewModel(Strings.WorkspaceLoading, "Database"));
        Items = [Users, Roles];
    }

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>Folder name.</summary>
    public string Name => Strings.SecurityFolder;

    /// <summary>Users and roles.</summary>
    public IReadOnlyList<PrincipalFolderViewModel> Items { get; }

    /// <summary>Those who can connect.</summary>
    public PrincipalFolderViewModel Users { get; }

    /// <summary>Those who cannot.</summary>
    public PrincipalFolderViewModel Roles { get; }

    /// <summary>Task of the last read, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    private bool _loaded;

    private protected override void OnExpandedChanged(bool expanded)
    {
        if (expanded && !_loaded)
        {
            _loaded = true;
            Loading = LoadAsync();
        }
    }

    /// <summary>Reads the list again.</summary>
    public Task RefreshAsync()
    {
        _loaded = true;
        return Loading = LoadAsync();
    }

    private async Task LoadAsync()
    {
        var list = await _read();
        Users.Items.Clear();
        Roles.Items.Clear();
        if (list.IsFailure)
        {
            // Read again the next time it is opened.
            _loaded = false;
            Users.Items.Add(new ExplorerLeafViewModel(Messages.Translate(list.Error?.Message) ?? Strings.WorkspaceLoading, "Close"));
            return;
        }

        foreach (var principal in list.Value.Where(p => !p.IsSystem))
        {
            var folder = principal.IsRole ? Roles : Users;
            folder.Items.Add(new PrincipalNodeViewModel(this, principal));
        }
    }
}

/// <summary>The users, or the roles.</summary>
public sealed class PrincipalFolderViewModel : ExplorerItemViewModel
{
    internal PrincipalFolderViewModel(SecurityFolderViewModel security, string name, bool isRoles)
    {
        Security = security;
        Name = name;
        IsRoles = isRoles;
    }

    /// <summary>The folder above.</summary>
    public SecurityFolderViewModel Security { get; }

    /// <summary>Whether it holds roles.</summary>
    public bool IsRoles { get; }

    /// <summary>Text of "new" in its menu.</summary>
    public string NewText => IsRoles ? Strings.SecurityNewRoleMenu : Strings.SecurityNewUserMenu;

    /// <summary>Folder name.</summary>
    public string Name { get; }

    /// <summary>The users or roles.</summary>
    public ObservableCollection<ExplorerItemViewModel> Items { get; } = [];
}

/// <summary>A user or role in the tree.</summary>
public sealed class PrincipalNodeViewModel : ExplorerItemViewModel
{
    internal PrincipalNodeViewModel(SecurityFolderViewModel folder, PrincipalDto principal)
    {
        Folder = folder;
        Workspace = folder.Workspace;
        Principal = principal;
    }

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>The security folder of the connection.</summary>
    public SecurityFolderViewModel Folder { get; }

    /// <summary>What the list said about it.</summary>
    public PrincipalDto Principal { get; }

    /// <summary>Name.</summary>
    public string Name => Principal.Name;

    /// <summary>Level, on servers that have two.</summary>
    public string LevelText => Principal.Scope switch
    {
        PrincipalScopes.Login or PrincipalScopes.ServerRole => Strings.SecurityAtServer,
        PrincipalScopes.User or PrincipalScopes.DatabaseRole => Strings.SecurityAtDatabase,
        _ => string.Empty,
    };
}
