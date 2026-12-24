using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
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
    }

    /// <summary>The tab that creates a user or a role.</summary>
    public static PrincipalViewModel New(IUseCaseRunner useCases, SessionWorkspaceViewModel workspace, bool role) =>
        new(useCases, workspace, string.Empty) { IsNew = true, NewIsRole = role };

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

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
    /// <summary>What the screen shows and what it does not.</summary>
    public string Intro => Strings.SecurityIntro;
#pragma warning restore CA1822

    private Guid Session => Workspace.Session.SessionId.Value;

    private bool _loaded;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => _loaded ? Task.CompletedTask : LoadAsync();

    partial void OnGrantTypeChanged(string? value)
    {
        GrantPrivileges = value is not null && _features?.Privileges.TryGetValue(value, out var names) == true ? names : [];
        GrantPrivilege = GrantPrivileges.Count > 0 ? GrantPrivileges[0] : null;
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
        var features = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessFeatures>>(
            uc => uc.GetFeaturesAsync(Session, CancellationToken.None));
        if (!features.IsSuccess)
        {
            Fail(features.Error?.Message);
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
            Fail(list.Error?.Message);
            return;
        }

        if (IsNew)
        {
            AttributeCanLogin = !NewIsRole;
            AvailableRoles = [];
            return;
        }

        var read = await _useCases.RunAsync<IAccessControlUseCases, Result<PrincipalDetailsDto>>(
            uc => uc.GetPrincipalAsync(Session, Name, Scope, CancellationToken.None));
        if (!read.IsSuccess)
        {
            Fail(read.Error?.Message);
            return;
        }

        var details = read.Value;
        var principal = details.Principal;
        ShowAttributes(principal.IsRole);
        General = Describe(principal);
        AttributeCanLogin = principal.CanLogin;
        AttributeSuperuser = principal.Superuser;
        AttributeCreateDatabase = principal.CreateDatabase;
        AttributeCreateRole = principal.CreateRole;
        AttributeReplication = principal.Replication;
        AttributeInherit = principal.Inherit;
        ConnectionLimit = principal.ConnectionLimit is > 0 and var limit ? limit.ToString(CultureInfo.InvariantCulture) : string.Empty;
        ValidUntil = principal.ValidUntil is null or "infinity" ? string.Empty : principal.ValidUntil;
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
        bool Has(string name) => _features?.Attributes.Contains(name) == true;
        ShowSuperuser = Has(nameof(PrincipalOptions.Superuser));
        ShowCreateDatabase = Has(nameof(PrincipalOptions.CreateDatabase));
        ShowCreateRole = Has(nameof(PrincipalOptions.CreateRole));
        ShowReplication = Has(nameof(PrincipalOptions.Replication));
        ShowInherit = Has(nameof(PrincipalOptions.Inherit));
        ShowConnectionLimit = Has(nameof(PrincipalOptions.ConnectionLimit));
        ShowValidUntil = Has(nameof(PrincipalOptions.ValidUntil));
        ShowLogin = Has(nameof(PrincipalOptions.Login)) && IsNew && !isRole && !NewInServer;
        ShowPassword = !isRole && (!HasScopes || (IsNew ? NewInServer : Scope == PrincipalScopes.Login));
    }

    partial void OnNewInServerChanged(bool value) => ShowAttributes(NewIsRole);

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

    [RelayCommand]
    private void AddCreate()
    {
        var name = NewName.Trim();
        if (name.Length == 0)
        {
            Fail(Strings.SecurityNameRequired);
            return;
        }

        if (Options() is not { } options || !PasswordOk(out var password))
        {
            return;
        }

        string? scope = !HasScopes ? null
            : NewInServer ? (NewIsRole ? PrincipalScopes.ServerRole : PrincipalScopes.Login)
            : (NewIsRole ? PrincipalScopes.DatabaseRole : PrincipalScopes.User);
        foreach (var earlier in Pending.Where(p => p.Change.Kind == AccessChangeKind.CreatePrincipal).ToList())
        {
            Pending.Remove(earlier);
        }

        Queue(new AccessChange(AccessChangeKind.CreatePrincipal, name, scope, Options: options, Password: ShowPassword ? password : null),
            Strings.Format(Strings.SecurityPendingCreate, name));
    }

    [RelayCommand]
    private void AddAttributes()
    {
        if (Options() is { } options)
        {
            Queue(new AccessChange(AccessChangeKind.AlterPrincipal, Name, Scope, Options: options), Strings.SecurityPendingAttributes);
        }
    }

    [RelayCommand]
    private void AddPassword()
    {
        if (!PasswordOk(out var password))
        {
            return;
        }

        if (password is null)
        {
            Fail(Strings.SecurityPasswordRequired);
            return;
        }

        Queue(new AccessChange(AccessChangeKind.SetPassword, Name, Scope, Password: password), Strings.SecurityPendingPassword);
        Password = PasswordAgain = string.Empty;
    }

    [RelayCommand]
    private void AddRole()
    {
        if (RoleToAdd is { } role)
        {
            Queue(new AccessChange(AccessChangeKind.GrantRole, Name, Scope, Role: role, WithOption: RoleWithAdmin && !HasScopes),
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
            objects.Add((hasSchema ? schema : null, name));
        }
        else if (type == "table" && schema.Length > 0)
        {
            var tables = await _useCases.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(
                uc => uc.ExecuteAsync(Session, CancellationToken.None));
            if (!tables.IsSuccess)
            {
                Fail(tables.Error?.Message);
                return;
            }

            // Servers without schemas (MySQL) name the database there.
            objects.AddRange(tables.Value.Where(t => t.Schema is null || t.Schema == schema).Select(t => ((string?)schema, t.Name)));
        }
        else if (type == "global")
        {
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
        if (Pending.Count == 0)
        {
            Fail(Strings.SecurityNothingPending);
            return;
        }

        IReadOnlyList<AccessChange> changes = [.. Pending.Select(p => p.Change)];
        var preview = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessPreviewDto>>(
            uc => uc.PreviewAsync(Session, changes, CancellationToken.None));
        if (!preview.IsSuccess)
        {
            Fail(preview.Error?.Message);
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
        var applied = await _useCases.RunAsync<IAccessControlUseCases, Result<AccessApplyResultDto>>(
            uc => uc.ApplyAsync(Session, changes, token, CancellationToken.None));
        if (!applied.IsSuccess || !applied.Value.Applied)
        {
            var message = applied.IsSuccess ? applied.Value.ErrorMessage : applied.Error?.Message;
            if (applied.IsSuccess && applied.Value.StepsApplied > 0)
            {
                message = Strings.Format(Strings.SecurityPartial, applied.Value.StepsApplied, applied.Value.Steps, message ?? string.Empty);
            }

            Fail(message);
            UserNotices.Post(true, message ?? string.Empty);
            return;
        }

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
    }

    private static string Text(AccessWarningKind warning) => warning switch
    {
        AccessWarningKind.OwnAccess => Strings.SecurityWarnOwn,
        AccessWarningKind.LosesLogin => Strings.SecurityWarnLogin,
        AccessWarningKind.Drop => Strings.SecurityWarnDrop,
        AccessWarningKind.Public => Strings.SecurityWarnPublic,
        AccessWarningKind.LastSuperuser => Strings.SecurityWarnSuperuser,
        _ => Strings.SecurityWarnPartial,
    };

    private static string Describe(PrincipalDto p)
    {
        static string Flag(string label, bool value) => $"{label}: {(value ? Strings.SecurityYes : Strings.SecurityNo)}";
        return string.Join("   ", Flag(Strings.SecurityCanLogin, p.CanLogin), Flag(Strings.SecuritySuperuser, p.Superuser));
    }
}
