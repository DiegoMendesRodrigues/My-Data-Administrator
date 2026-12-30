using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A privilege line of the screen.</summary>
/// <param name="Type">Kind of object.</param>
/// <param name="Object">Schema and name.</param>
/// <param name="Privilege">Privilege.</param>
/// <param name="Grantable">With the grant option.</param>
/// <param name="Origin">Direct, or through whom.</param>
/// <param name="Source">What the server said.</param>
public sealed record PrivilegeRow(string Type, string Object, string Privilege, string Grantable, string Origin, PrivilegeDto Source);

/// <summary>A change waiting to be applied.</summary>
/// <param name="Change">The change.</param>
/// <param name="Text">How it is listed.</param>
public sealed record PendingAccessChange(AccessChange Change, string Text);

/// <summary>
/// The tab of one user or role (ADR-MDA-069): attributes, roles and privileges. Changes are collected, previewed as SQL with the
/// passwords masked and applied together.
/// </summary>
public sealed partial class PrincipalViewModel : PageViewModel
{
    private readonly IUseCaseRunner _useCases;
    private AccessFeatures? _features;
    private string? _token;
    private IReadOnlyList<AccessChange> _previewed = [];

    /// <summary>The tab of an existing user or role.</summary>
    public PrincipalViewModel(IUseCaseRunner useCases, SessionWorkspaceViewModel workspace, string name, string? scope = null)
    {
        _useCases = useCases;
        Workspace = workspace;
        Name = name;
        Scope = scope;
        Pending.CollectionChanged += (_, _) => RefreshTree();
    }

    /// <summary>The tab that creates a user or a role.</summary>
    public static PrincipalViewModel New(IUseCaseRunner useCases, SessionWorkspaceViewModel workspace, bool role) =>
        new(useCases, workspace, string.Empty) { IsNew = true, NewIsRole = role };

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>Progress of what is being asked of the server.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>User or role; empty while it is being created.</summary>
    public string Name { get; private set; }

    /// <summary>Server or database level (SQL Server).</summary>
    public string? Scope { get; private set; }

    /// <summary>Raised after changes were applied, so the tree reads again.</summary>
    public event EventHandler? Applied;

    /// <inheritdoc />
    public override string Title => IsNew ? (NewIsRole ? Strings.SecurityNewRole : Strings.SecurityNewUser) : Name;

    /// <inheritdoc />
    public override string? IconConnectorId => Workspace.Profile.ConnectorId;

    /// <summary>Whether this tab is creating.</summary>
    [ObservableProperty]
    private bool _isNew;

    /// <summary>Whether it is creating a role rather than a user.</summary>
    public bool NewIsRole { get; private init; }

    /// <summary>Name typed for the new one.</summary>
    [ObservableProperty]
    private string _newName = string.Empty;

    /// <summary>Server or database level for the new one.</summary>
    [ObservableProperty]
    private bool _newInServer;

    /// <summary>Whether the server separates server and database principals.</summary>
    [ObservableProperty]
    private bool _hasScopes;

    /// <summary>Lines of the general attributes.</summary>
    [ObservableProperty]
    private string _general = string.Empty;

    /// <summary>Roles it belongs to.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _memberOf = [];

    /// <summary>Who belongs to it.</summary>
    [ObservableProperty]
    private string _members = string.Empty;

    /// <summary>The grants.</summary>
    [ObservableProperty]
    private IReadOnlyList<PrivilegeRow> _privileges = [];

    /// <summary>Result of the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether changes can be made: not on a read-only connection.</summary>
    [ObservableProperty]
    private bool _canEdit;

    [ObservableProperty]
    private bool _attributeCanLogin = true;

    /// <summary>Whether "can connect" means something for this principal.</summary>
    [ObservableProperty]
    private bool _showCanLogin;

    /// <summary>Whether any of the server-wide permissions is offered.</summary>
    [ObservableProperty]
    private bool _showAccountPermissions;

    /// <summary>Whether there is anything to fill in and save.</summary>
    [ObservableProperty]
    private bool _showForm;

    [ObservableProperty]
    private bool _attributeSuperuser;

    [ObservableProperty]
    private bool _attributeCreateDatabase;

    [ObservableProperty]
    private bool _attributeCreateRole;

    [ObservableProperty]
    private bool _attributeReplication;

    [ObservableProperty]
    private bool _attributeInherit = true;

    [ObservableProperty]
    private string _connectionLimit = string.Empty;

    [ObservableProperty]
    private string _validUntil = string.Empty;

    [ObservableProperty]
    private string _login = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _passwordAgain = string.Empty;

    [ObservableProperty]
    private bool _showSuperuser;

    [ObservableProperty]
    private bool _showCreateDatabase;

    [ObservableProperty]
    private bool _showCreateRole;

    [ObservableProperty]
    private bool _showReplication;

    [ObservableProperty]
    private bool _showInherit;

    [ObservableProperty]
    private bool _showConnectionLimit;

    [ObservableProperty]
    private bool _showValidUntil;

    [ObservableProperty]
    private bool _showLogin;

    [ObservableProperty]
    private bool _showPassword;

    /// <summary>Roles that can be given.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _availableRoles = [];

    [ObservableProperty]
    private string? _roleToAdd;

    [ObservableProperty]
    private bool _roleWithAdmin;

    [ObservableProperty]
    private string? _selectedRole;

    /// <summary>Kinds of object that take privileges.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _objectTypes = [];

    [ObservableProperty]
    private string? _grantType;

    /// <summary>Privileges of the chosen kind.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _grantPrivileges = [];

    [ObservableProperty]
    private string? _grantPrivilege;

    [ObservableProperty]
    private string _grantSchema = string.Empty;

    /// <summary>Object name; empty for every table of the schema.</summary>
    [ObservableProperty]
    private string _grantObject = string.Empty;

    [ObservableProperty]
    private bool _grantWithOption;

    [ObservableProperty]
    private PrivilegeRow? _selectedPrivilege;

    /// <summary>Changes not applied yet.</summary>
    public ObservableCollection<PendingAccessChange> Pending { get; } = [];

    [ObservableProperty]
    private PendingAccessChange? _selectedPending;

    /// <summary>The script of the preview, or <c>null</c> when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private string? _previewScript;

    /// <summary>Warnings of the preview.</summary>
    [ObservableProperty]
    private string _previewWarnings = string.Empty;

    /// <summary>Whether a preview is waiting for the answer.</summary>
    public bool HasPreview => PreviewScript is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>What a user, a role or PUBLIC is, and how the changes are saved.</summary>
    public string Intro => IsPublic ? Strings.SecurityIntroPublic : IsRole ? Strings.SecurityIntroRole : Strings.SecurityIntroUser;

    /// <summary>Title of the name field.</summary>
    public string NameTitle => NewIsRole ? Strings.SecurityRoleName : Strings.SecurityUserName;

    /// <summary>What to type in the name field.</summary>
    public string NameHelp => NewIsRole ? Strings.SecurityRoleNameHelp : IsHostBased ? Strings.SecurityHostNameHelp : Strings.SecurityUserNameHelp;

    /// <summary>Example of a name.</summary>
    public string NameExample => NewIsRole ? "leitura" : IsHostBased ? "maria@%" : "maria";
#pragma warning restore CA1822

    /// <summary>The built-in group that stands for every user: it has nothing to edit here.</summary>
    public bool IsPublic => !IsNew && Name.Equals("public", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the attributes of an existing principal are summarised.</summary>
    public bool ShowGeneral => !IsNew && !IsPublic;

    /// <summary>Whether it can be dropped from this screen.</summary>
    public bool ShowDrop => !IsNew && !IsPublic;

    /// <summary>Whether the level of a new principal is chosen (SQL Server).</summary>
    public bool ShowServerLevel => IsNew && HasServerLevel;

    /// <summary>Whether a role can be given with the right to give it to others.</summary>
    public bool ShowAdminOption => _features is { AdminOption: true };

    private bool HasServerLevel => _features?.Scopes.Contains(PrincipalScopes.Login) == true;

    /// <summary>Whether this is not <see cref="IsPublic"/>.</summary>
    public bool IsNotPublic => !IsPublic;

    /// <summary>Whether the roles of the principal are shown.</summary>
    public bool ShowRoles => !IsPublic && _features?.Roles != false;

    /// <summary>Whether privileges can be given here.</summary>
    public bool ShowGrants => !IsPublic && _features?.Privileges.Count != 0;

    private bool IsRole { get; set; }

    // Whether the server says this is the user of the connection, whose password the vault keeps.
    private bool _isOwnUser;

    // The password just set, kept only while the question about the vault is on screen.
    private NewPassword? _forVault;

    /// <summary>The question about the saved password, or <c>null</c> when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVaultQuestion))]
    private string? _vaultQuestion;

    /// <summary>Whether the application is offering to update the saved password.</summary>
    public bool HasVaultQuestion => VaultQuestion is not null;

    private void DropVaultQuestion()
    {
        _forVault = null;
        VaultQuestion = null;
    }

    [RelayCommand]
    private void KeepVault() => DropVaultQuestion();

    [RelayCommand]
    private async Task UpdateVaultAsync()
    {
        if (_forVault is not { } password)
        {
            return;
        }

        DropVaultQuestion();
        var updated = await _useCases.RunAsync<IUpdateConnectionPasswordUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(Workspace.Profile.Id, Workspace.Profile.UserName, password.Value, CancellationToken.None));
        if (!updated.IsSuccess)
        {
            Fail(Strings.Format(Strings.SecurityVaultFailed, Messages.Translate(updated.Error?.Message) ?? string.Empty));
            return;
        }

        StatusIsError = false;
        Status = Strings.SecurityVaultUpdated;
        UserNotices.Post(false, Strings.SecurityVaultUpdated);
    }

    // The privilege tree (ADR-MDA-069): schemas or databases, and the objects of the chosen kind.
    private IReadOnlyList<PrivilegeNodeViewModel> _roots = [];
    private readonly Dictionary<string, IReadOnlyList<DatabaseObject>> _objects = new(StringComparer.Ordinal);
    private IReadOnlyList<DatabaseObject>? _schemas;
    private bool _refreshingTree;

    /// <summary>The lines of the tree.</summary>
    public ObservableCollection<PrivilegeNodeViewModel> PrivilegeTree { get; } = [];

    /// <summary>Whether the chosen kind of object is marked in the tree rather than typed.</summary>
    // A database without schemas (Firebird) has no tree to show: the object is typed.
    public bool ShowTree => _schemas is not { Count: 0 } && (IsObjectKind || IsContainerKind);

    /// <summary>Whether the object is typed: privileges of a database or of the server.</summary>
    public bool ShowObjectFields => !ShowTree;

    private bool IsObjectKind => GrantType is "table" or "view" or "sequence";

    // MySQL names a schema "database".
    private bool IsContainerKind => GrantType == "schema" || (GrantType == "database" && IsHostBased);

    partial void OnGrantPrivilegeChanged(string? value) => RefreshTree();

    private async Task ReadSchemasAsync()
    {
        _objects.Clear();
        _schemas = null;
        var read = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(Session, new MetadataQuery(null, null, null, SessionWorkspaceViewModel.MetadataLimit, null), CancellationToken.None));
        if (!read.IsSuccess)
        {
            Fail(Messages.Translate(read.Error?.Message));
        }
        else
        {
            _schemas = [.. read.Value.Where(o => o.Kind == DatabaseObjectKind.Schema)];
        }

        BuildTree();
    }

    private void BuildTree()
    {
        _roots = !ShowTree || _schemas is null ? [] : [.. _schemas.Select(s => IsObjectKind
            ? new PrivilegeNodeViewModel(this, s.Name, metadataId: s.Id)
            : new PrivilegeNodeViewModel(this, s.Name))];
        PrivilegeTree.Clear();
        foreach (var root in _roots)
        {
            if (root.IsGroup)
            {
                root.Children.Add(new PrivilegeNodeViewModel(null, Strings.WorkspaceLoading));
            }

            PrivilegeTree.Add(root);
        }

        OnPropertyChanged(nameof(ShowTree));
        OnPropertyChanged(nameof(ShowObjectFields));
        RefreshTree();
    }

    internal async Task LoadObjectsAsync(PrivilegeNodeViewModel group)
    {
        if (group.IsLoaded || group.MetadataId is not { } id)
        {
            return;
        }

        if (!_objects.TryGetValue(id, out var objects))
        {
            var read = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
                uc => uc.ExecuteAsync(Session, new MetadataQuery(id, null, null, SessionWorkspaceViewModel.MetadataLimit, null), CancellationToken.None));
            if (!read.IsSuccess)
            {
                Fail(Messages.Translate(read.Error?.Message));
                return;
            }

            _objects[id] = objects = read.Value;
        }

        // The kind may have changed while the server answered.
        if (group.IsLoaded || !_roots.Contains(group))
        {
            return;
        }

        group.Children.Clear();
        foreach (var item in objects.Where(IsOfChosenKind))
        {
            group.Children.Add(new PrivilegeNodeViewModel(this, item.Name, group.Name));
        }

        group.IsLoaded = true;
        RefreshTree();
    }

    private bool IsOfChosenKind(DatabaseObject item) => GrantType switch
    {
        "table" => item.Kind == DatabaseObjectKind.Table,
        "view" => item.Kind is DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView,
        _ => item.Kind == DatabaseObjectKind.Sequence,
    };

    // A box was marked or cleared: on a schema of objects, every object of it.
    internal async Task MarkAsync(PrivilegeNodeViewModel node, bool wanted)
    {
        if (node.IsGroup)
        {
            await LoadObjectsAsync(node);
            if (!node.IsLoaded)
            {
                RefreshTree();
                return;
            }
        }

        _refreshingTree = true;
        foreach (var target in node.IsGroup ? [.. node.Children] : new[] { node })
        {
            Mark(target, wanted);
        }

        _refreshingTree = false;
        RefreshTree();
    }

    private void Mark(PrivilegeNodeViewModel node, bool wanted)
    {
        if (GrantType is not { } type || GrantPrivilege is not { } privilege)
        {
            return;
        }

        var earlier = Pending.Where(p => Concerns(p.Change, node)).ToList();
        foreach (var change in earlier)
        {
            DropPreview();
            Pending.Remove(change);
        }

        if (wanted == Direct(node))
        {
            return;
        }

        var label = node.Schema is null ? node.Name : $"{node.Schema}.{node.Name}";
        Queue(
            new AccessChange(wanted ? AccessChangeKind.GrantPrivilege : AccessChangeKind.RevokePrivilege, Name, Scope,
                ObjectType: type, Schema: node.Schema, Object: node.Name, Privilege: privilege, WithOption: wanted && GrantWithOption),
            Strings.Format(wanted ? Strings.SecurityPendingGrant : Strings.SecurityPendingRevoke, privilege, label));
    }

    private bool Concerns(AccessChange change, PrivilegeNodeViewModel node) =>
        change.Kind is AccessChangeKind.GrantPrivilege or AccessChangeKind.RevokePrivilege
        && change.ObjectType == GrantType && change.Privilege == GrantPrivilege && change.Schema == node.Schema && change.Object == node.Name;

    private IEnumerable<PrivilegeDto> Granted(PrivilegeNodeViewModel node) => Privileges.Select(p => p.Source).Where(p =>
        p.ObjectType == GrantType && p.Privilege == GrantPrivilege
        && (node.Schema is null ? (p.Object ?? p.Schema) == node.Name : p.Schema == node.Schema && p.Object == node.Name));

    private bool Direct(PrivilegeNodeViewModel node) => Granted(node).Any(p => p.Direct);

    private void RefreshTree()
    {
        if (_refreshingTree)
        {
            return;
        }

        foreach (var root in _roots)
        {
            if (!root.IsGroup)
            {
                Refresh(root);
            }
            else if (!root.IsLoaded)
            {
                // Before the objects are read, only whether something of the schema is granted is known.
                var some = Privileges.Any(p => p.Source.Direct && p.Source.ObjectType == GrantType && p.Source.Privilege == GrantPrivilege
                    && p.Source.Schema == root.Name);
                root.Show(some ? null : false);
            }
            else
            {
                foreach (var child in root.Children)
                {
                    Refresh(child);
                }

                var marked = root.Children.Count(c => c.IsChecked == true);
                root.Show(marked == 0 ? false : marked == root.Children.Count ? true : null);
            }
        }
    }

    private void Refresh(PrivilegeNodeViewModel node)
    {
        var pending = Pending.LastOrDefault(p => Concerns(p.Change, node));
        var through = Granted(node).Where(p => !p.Direct).Select(p => p.Grantee).Distinct(StringComparer.Ordinal).ToList();
        node.Show(
            pending is null ? Direct(node) : pending.Change.Kind == AccessChangeKind.GrantPrivilege,
            through.Count == 0 ? string.Empty : Strings.Format(Strings.SecurityThrough, string.Join(", ", through)));
    }

    // Only the MySQL family commits each grant on its own, and it is also the one that writes users as user@host.
    private bool IsHostBased => _features is { HostQualifiedNames: true };

    private PrincipalOptions? _loadedOptions;

    private Guid Session => Workspace.Session.SessionId.Value;

    private bool _loaded;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => _loaded ? Task.CompletedTask : LoadAsync();

    partial void OnGrantTypeChanged(string? value)
    {
        GrantPrivileges = value is not null && _features?.Privileges.TryGetValue(value, out var names) == true ? names : [];
        GrantPrivilege = GrantPrivileges.Count > 0 ? GrantPrivileges[0] : null;
        BuildTree();
    }

    // A preview shows what was in the list: any change to it, or to the password, asks for another.
    private void DropPreview()
    {
        PreviewScript = null;
        _token = null;
        _previewed = [];
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        _loaded = true;
        StatusIsError = false;
        using var progress = Operation.Begin(Strings.ItemWaitingServer, cancellable: false);
        var features = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessFeatures>>(
            uc => uc.GetFeaturesAsync(Session, CancellationToken.None));
        if (!features.IsSuccess)
        {
            Fail(Messages.Translate(features.Error?.Message));
            return;
        }

        _features = features.Value;
        HasScopes = _features.Scopes.Count > 0;
        ObjectTypes = [.. _features.Privileges.Keys];
        GrantType ??= ObjectTypes.Contains("table") ? "table" : ObjectTypes.FirstOrDefault();
        CanEdit = !Workspace.IsReadOnly;
        ShowAttributes(isRole: NewIsRole);

        var list = await _useCases.RunAsync<IAccessControlUseCases, Result<IReadOnlyList<PrincipalDto>>>(
            uc => uc.ListPrincipalsAsync(Session, CancellationToken.None));
        if (!list.IsSuccess)
        {
            Fail(Messages.Translate(list.Error?.Message));
            return;
        }

        if (IsNew)
        {
            Status = null;
            AttributeCanLogin = !NewIsRole;
            ShowAttributes(NewIsRole);
            AvailableRoles = [];
            return;
        }

        var read = await _useCases.RunAsync<IAccessControlUseCases, Result<PrincipalDetailsDto>>(
            uc => uc.GetPrincipalAsync(Session, Name, Scope, CancellationToken.None));
        if (!read.IsSuccess)
        {
            Fail(Messages.Translate(read.Error?.Message));
            return;
        }

        var details = read.Value;
        var principal = details.Principal;
        _isOwnUser = principal.IsCurrent;
        General = Describe(principal);
        AttributeCanLogin = principal.CanLogin;
        AttributeSuperuser = principal.Superuser;
        AttributeCreateDatabase = principal.CreateDatabase;
        AttributeCreateRole = principal.CreateRole;
        AttributeReplication = principal.Replication;
        AttributeInherit = principal.Inherit;
        ConnectionLimit = principal.ConnectionLimit is > 0 and var limit ? limit.ToString(CultureInfo.InvariantCulture) : string.Empty;
        ValidUntil = principal.ValidUntil is null or "infinity" ? string.Empty : principal.ValidUntil;
        ShowAttributes(principal.IsRole);
        _loadedOptions = Options();
        MemberOf = [.. details.MemberOf.Select(m => m.Name)];
        Members = details.Members.Count == 0
            ? Strings.SecurityNone
            : string.Join(", ", details.Members.Select(m => m.AdminOption ? $"{m.Name} (ADMIN)" : m.Name));
        AvailableRoles = [.. list.Value
            .Where(p => p.IsRole && p.Name != Name && !MemberOf.Contains(p.Name) && SameLevel(p.Scope))
            .Select(p => p.Name)];
        Privileges = [.. details.Privileges.Select(p => new PrivilegeRow(
            p.ObjectType,
            p.Schema is { } schema ? $"{schema}.{p.Object}" : p.Object ?? string.Empty,
            p.Privilege,
            p.Grantable ? Strings.SecurityYes : string.Empty,
            p.Direct ? Strings.SecurityDirect : Strings.Format(Strings.SecurityThrough, p.Grantee),
            p))];
        if (!IsPublic)
        {
            await ReadSchemasAsync();
            if (StatusIsError)
            {
                return;
            }
        }

        var when = details.CollectedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        StatusIsError = false;
        Status = details.Truncated
            ? Strings.Format(Strings.SecurityTruncated, details.Privileges.Count)
            : Strings.Format(Strings.SecurityReadAt, when);
    }

    private bool SameLevel(string? roleScope) => Scope switch
    {
        null => true,
        PrincipalScopes.Login or PrincipalScopes.ServerRole => roleScope == PrincipalScopes.ServerRole,
        _ => roleScope == PrincipalScopes.DatabaseRole,
    };

    private void ShowAttributes(bool isRole)
    {
        IsRole = isRole;
        bool Has(string name) => _features?.Attributes.Contains(name) == true;
        // Without a server level (Oracle, Firebird, contained users) it is the user that signs in and has the password.
        var isLogin = !HasScopes || (!HasServerLevel ? !isRole : IsNew ? NewInServer : Scope == PrincipalScopes.Login);
        ShowSuperuser = Has(nameof(PrincipalOptions.Superuser));
        ShowCreateDatabase = Has(nameof(PrincipalOptions.CreateDatabase));
        ShowCreateRole = Has(nameof(PrincipalOptions.CreateRole));
        ShowReplication = Has(nameof(PrincipalOptions.Replication));
        ShowInherit = Has(nameof(PrincipalOptions.Inherit));
        ShowAccountPermissions = ShowSuperuser || ShowCreateDatabase || ShowCreateRole || ShowReplication || ShowInherit;

        // A MySQL role never connects; on SQL Server only a login does.
        ShowCanLogin = Has(nameof(PrincipalOptions.CanLogin)) && !(IsHostBased && isRole) && (!HasScopes || (!isRole && isLogin));
        ShowConnectionLimit = Has(nameof(PrincipalOptions.ConnectionLimit)) && ShowCanLogin && AttributeCanLogin;
        ShowValidUntil = Has(nameof(PrincipalOptions.ValidUntil)) && ShowCanLogin && AttributeCanLogin;
        ShowLogin = Has(nameof(PrincipalOptions.Login)) && IsNew && !isRole && !NewInServer;
        OnPropertyChanged(nameof(ShowAdminOption));
        OnPropertyChanged(nameof(ShowRoles));
        OnPropertyChanged(nameof(ShowGrants));
        ShowPassword = !isRole && isLogin;
        ShowForm = !IsPublic && (IsNew || ShowCanLogin || ShowAccountPermissions || ShowPassword);
        OnPropertyChanged(nameof(Intro));
        OnPropertyChanged(nameof(NameHelp));
        OnPropertyChanged(nameof(NameExample));
        OnPropertyChanged(nameof(ShowGeneral));
        OnPropertyChanged(nameof(ShowDrop));
        OnPropertyChanged(nameof(ShowServerLevel));
    }

    partial void OnNewInServerChanged(bool value) => ShowAttributes(NewIsRole);

    partial void OnAttributeCanLoginChanged(bool value) => ShowAttributes(IsRole);

    private PrincipalOptions? Options()
    {
        long? limit = null;
        if (ConnectionLimit.Trim().Length > 0)
        {
            if (!long.TryParse(ConnectionLimit, NumberStyles.None, CultureInfo.InvariantCulture, out var typed))
            {
                Fail(Strings.SecurityBadLimit);
                return null;
            }

            limit = typed;
        }

        return new PrincipalOptions(
            AttributeCanLogin, AttributeSuperuser, AttributeCreateDatabase, AttributeCreateRole, AttributeReplication,
            AttributeInherit, limit, ValidUntil.Trim().Length == 0 ? null : ValidUntil.Trim(),
            Login.Trim().Length == 0 ? null : Login.Trim());
    }

    private bool PasswordOk(out NewPassword? password)
    {
        password = null;
        if (Password != PasswordAgain)
        {
            Fail(Strings.SecurityPasswordMismatch);
            return false;
        }

        password = Password.Length == 0 ? null : new NewPassword(Password);
        return true;
    }

    private void Fail(string? message)
    {
        StatusIsError = true;
        Status = message;
    }

    private void Queue(AccessChange change, string text)
    {
        DropPreview();
        Pending.Add(new PendingAccessChange(change, text));
        StatusIsError = false;
        Status = Strings.Format(Strings.SecurityPendingCount, Pending.Count);
    }

    /// <summary>Collects what was filled in and shows the SQL; nothing reaches the server before "Apply".</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsNew ? !QueueCreate() : !QueueForm())
        {
            return;
        }

        await PreviewAsync();
    }

    /// <summary>Throws away what was filled in and the changes not applied.</summary>
    [RelayCommand]
    private async Task CancelEditAsync()
    {
        DropPreview();
        DropVaultQuestion();
        Pending.Clear();
        Password = PasswordAgain = string.Empty;
        if (IsNew)
        {
            NewName = ConnectionLimit = ValidUntil = Login = string.Empty;
            NewInServer = AttributeSuperuser = AttributeCreateDatabase = AttributeCreateRole = AttributeReplication = false;
            AttributeInherit = true;
            AttributeCanLogin = !NewIsRole;
            Status = null;
            return;
        }

        await LoadAsync();
    }

    private void Unqueue(AccessChangeKind kind)
    {
        foreach (var earlier in Pending.Where(p => p.Change.Kind == kind).ToList())
        {
            Pending.Remove(earlier);
        }
    }

    private bool QueueCreate()
    {
        var name = NewName.Trim();
        if (name.Length == 0)
        {
            Fail(Strings.SecurityNameRequired);
            return false;
        }

        if (Options() is not { } options || !PasswordOk(out var password))
        {
            return false;
        }

        // Without a password the MySQL script would create a role instead of the user that was asked for.
        if (IsHostBased && !NewIsRole && password is null)
        {
            Fail(Strings.SecurityPasswordRequired);
            return false;
        }

        string? scope = !HasScopes ? null
            : NewInServer && HasServerLevel ? (NewIsRole ? PrincipalScopes.ServerRole : PrincipalScopes.Login)
            : (NewIsRole ? PrincipalScopes.DatabaseRole : PrincipalScopes.User);
        Unqueue(AccessChangeKind.CreatePrincipal);
        Queue(new AccessChange(AccessChangeKind.CreatePrincipal, name, scope, Options: options, Password: ShowPassword ? password : null),
            Strings.Format(Strings.SecurityPendingCreate, name));
        return true;
    }

    private bool QueueForm()
    {
        if (Options() is not { } options || !PasswordOk(out var password))
        {
            return false;
        }

        if (options != _loadedOptions)
        {
            Unqueue(AccessChangeKind.AlterPrincipal);
            Queue(new AccessChange(AccessChangeKind.AlterPrincipal, Name, Scope, Options: options), Strings.SecurityPendingAttributes);
        }

        if (ShowPassword && password is not null)
        {
            Unqueue(AccessChangeKind.SetPassword);
            Queue(new AccessChange(AccessChangeKind.SetPassword, Name, Scope, Password: password), Strings.SecurityPendingPassword);
        }

        if (Pending.Count == 0)
        {
            Fail(Strings.SecurityNothingPending);
            return false;
        }

        return true;
    }

    [RelayCommand]
    private void AddRole()
    {
        if (RoleToAdd is { } role)
        {
            Queue(new AccessChange(AccessChangeKind.GrantRole, Name, Scope, Role: role, WithOption: RoleWithAdmin && ShowAdminOption),
                Strings.Format(Strings.SecurityPendingGrantRole, role));
        }
    }

    [RelayCommand]
    private void RemoveRole()
    {
        if (SelectedRole is { } role)
        {
            Queue(new AccessChange(AccessChangeKind.RevokeRole, Name, Scope, Role: role), Strings.Format(Strings.SecurityPendingRevokeRole, role));
        }
    }

    [RelayCommand]
    private async Task AddGrantAsync()
    {
        if (GrantType is not { } type || GrantPrivilege is not { } privilege)
        {
            return;
        }

        var schema = GrantSchema.Trim();
        var name = GrantObject.Trim();
        var objects = new List<(string? Schema, string Name)>();
        if (name.Length > 0)
        {
            var hasSchema = type is not ("database" or "schema" or "global");
            objects.Add((hasSchema && schema.Length > 0 ? schema : null, name));
        }
        else if (type == "table" && schema.Length > 0)
        {
            var tables = await _useCases.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(
                uc => uc.ExecuteAsync(Session, CancellationToken.None));
            if (!tables.IsSuccess)
            {
                Fail(Messages.Translate(tables.Error?.Message));
                return;
            }

            // Servers without schemas (MySQL) name the database there.
            objects.AddRange(tables.Value.Where(t => t.Schema is null || t.Schema == schema).Select(t => ((string?)schema, t.Name)));
        }
        else if (type == "global")
        {
            // Every object: the server has nothing to name.
            objects.Add((null, "*"));
        }

        if (objects.Count == 0)
        {
            Fail(Strings.SecurityObjectRequired);
            return;
        }

        foreach (var (of, item) in objects)
        {
            var label = of is null ? item : $"{of}.{item}";
            Queue(new AccessChange(AccessChangeKind.GrantPrivilege, Name, Scope, ObjectType: type, Schema: of, Object: item,
                    Privilege: privilege, WithOption: GrantWithOption),
                Strings.Format(Strings.SecurityPendingGrant, privilege, label));
        }
    }

    [RelayCommand]
    private void AddRevoke()
    {
        if (SelectedPrivilege?.Source is not { } source)
        {
            return;
        }

        if (!source.Direct || _features?.Privileges.TryGetValue(source.ObjectType, out var names) != true || !names!.Contains(source.Privilege))
        {
            Fail(Strings.SecurityNotRevocable);
            return;
        }

        Queue(new AccessChange(AccessChangeKind.RevokePrivilege, Name, Scope, ObjectType: source.ObjectType, Schema: source.Schema,
                Object: source.Object, Privilege: source.Privilege),
            Strings.Format(Strings.SecurityPendingRevoke, source.Privilege, SelectedPrivilege.Object));
    }

    [RelayCommand]
    private void AddDrop() => Queue(new AccessChange(AccessChangeKind.DropPrincipal, Name, Scope), Strings.Format(Strings.SecurityPendingDrop, Name));

    [RelayCommand]
    private void Discard()
    {
        DropPreview();
        if (SelectedPending is { } one)
        {
            Pending.Remove(one);
        }
        else
        {
            Pending.Clear();
        }
    }

    [RelayCommand]
    private async Task PreviewAsync()
    {
        DropPreview();
        DropVaultQuestion();
        if (Pending.Count == 0)
        {
            Fail(Strings.SecurityNothingPending);
            return;
        }

        IReadOnlyList<AccessChange> changes = [.. Pending.Select(p => p.Change)];
        using var progress = Operation.Begin(Strings.ItemWaitingServer, cancellable: false);
        var preview = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessPreviewDto>>(
            uc => uc.PreviewAsync(Session, changes, CancellationToken.None));
        if (!preview.IsSuccess)
        {
            Fail(Messages.Translate(preview.Error?.Message));
            return;
        }

        _previewed = changes;
        _token = preview.Value.Confirmation.Token;
        var warnings = preview.Value.Warnings.Select(Text).ToList();
        if (preview.Value.Confirmation.Production)
        {
            warnings.Insert(0, Strings.SecurityProduction);
        }

        PreviewWarnings = string.Join(Environment.NewLine, warnings);
        PreviewScript = string.Join(";" + Environment.NewLine, preview.Value.Script) + ";";
        StatusIsError = false;
        Status = null;
    }

    [RelayCommand]
    private void Cancel() => DropPreview();

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (_token is not { } token)
        {
            return;
        }

        var changes = _previewed;
        DropPreview();
        using var progress = Operation.Begin(Strings.ItemWaitingServer, cancellable: false);
        var applied = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessApplyResultDto>>(
            uc => uc.ApplyAsync(Session, changes, token, CancellationToken.None));
        if (!applied.IsSuccess || !applied.Value.Applied)
        {
            var message = applied.IsSuccess ? applied.Value.ErrorMessage : Messages.Translate(applied.Error?.Message);
            if (applied.IsSuccess && applied.Value.StepsApplied > 0)
            {
                message = Strings.Format(Strings.SecurityPartial, applied.Value.StepsApplied, applied.Value.Steps, message ?? string.Empty);
            }

            Fail(message);
            UserNotices.Post(true, message ?? string.Empty);
            return;
        }

        // Only the user of the connection has its password in the vault, and it changes there only with consent.
        var own = _isOwnUser && Workspace.Profile.Authentication == nameof(AuthenticationKind.UsernamePassword)
            ? changes.LastOrDefault(c => c.Kind == AccessChangeKind.SetPassword)?.Password
            : null;

        var created = changes.FirstOrDefault(c => c.Kind == AccessChangeKind.CreatePrincipal);
        var dropped = changes.Any(c => c.Kind == AccessChangeKind.DropPrincipal);
        Pending.Clear();
        Password = PasswordAgain = string.Empty;
        if (created is not null)
        {
            Name = created.Principal;
            Scope = created.Scope;
            IsNew = false;
            OnPropertyChanged(nameof(Title));
        }

        Applied?.Invoke(this, EventArgs.Empty);
        if (dropped)
        {
            CanEdit = false;
        }
        else
        {
            await LoadAsync();
        }

        StatusIsError = false;
        Status = Strings.SecurityApplied;
        UserNotices.Post(false, Strings.SecurityApplied);
        if (own is not null)
        {
            _forVault = own;
            VaultQuestion = Strings.Format(Strings.SecurityVaultQuestion, Workspace.Profile.Name);
        }
    }

    private static string Text(AccessWarningKind warning) => warning switch
    {
        AccessWarningKind.OwnAccess => Strings.SecurityWarnOwn,
        AccessWarningKind.LosesLogin => Strings.SecurityWarnLogin,
        AccessWarningKind.Drop => Strings.SecurityWarnDrop,
        AccessWarningKind.Public => Strings.SecurityWarnPublic,
        AccessWarningKind.LastSuperuser => Strings.SecurityWarnSuperuser,
        AccessWarningKind.NotSaved => Strings.SecurityWarnNotSaved,
        _ => Strings.SecurityWarnPartial,
    };

    private static string Describe(PrincipalDto p)
    {
        static string Flag(string label, bool value) => $"{label}: {(value ? Strings.SecurityYes : Strings.SecurityNo)}";
        return string.Join("   ", Flag(Strings.SecurityCanLogin, p.CanLogin), Flag(Strings.SecuritySuperuser, p.Superuser));
    }
}
