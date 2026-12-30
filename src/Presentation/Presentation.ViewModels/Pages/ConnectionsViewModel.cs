using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// Saved connections: create, edit, duplicate, delete, group, test and open sessions
/// (RF-MDA-001, RF-MDA-002, CA-MDA-001, CA-MDA-002).
/// </summary>
public sealed partial class ConnectionsViewModel(
    IUseCaseRunner useCases, WorkspaceHost workspaces, IFileDialogService files, IEditorDocumentFactory documents,
    IScriptFileService scripts, IStatementSplitter splitter, ISqlDialectRegistry dialects, ISqlCompletionService completion, ISimpleSelectAnalyzer simpleSelect, ISqlLineBreaker lineBreaker, ISqlFormatter formatter, Snippets.SnippetLibrary? snippets = null, ISqlParameterService? parameters = null)
    : PageViewModel
{
    /// <summary>Runner of the use cases, for the pages the shell creates on demand.</summary>
    internal IUseCaseRunner UseCases => useCases;

    /// <inheritdoc />
    public override string Title => Editor switch
    {
        null => Strings.NavConnections,
        { IsEditMode: true } => Strings.NavEditConnection,
        _ => Strings.ConnectionsNew,
    };

    private bool _watching;

    private void RefreshOpenFlags()
    {
        foreach (var item in Connections)
        {
            item.HasOpenSession = workspaces.IsOpen(item.Id);
        }
    }

    /// <summary>Saved profiles, ordered by name.</summary>
    public ObservableCollection<ConnectionItemViewModel> Connections { get; } = [];

    /// <summary>Profiles that match <see cref="Filter"/>, by group (ungrouped last).</summary>
    public ObservableCollection<ConnectionGroupViewModel> Groups { get; } = [];

    /// <summary>Whether a load is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    /// <summary>Message of the last failed load or action, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string? _errorMessage;

    /// <summary>The connection form while it is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    [NotifyPropertyChangedFor(nameof(Title))]
    private ConnectionEditorViewModel? _editor;

    /// <summary>Text that filters the list by name, group, connector or endpoint.</summary>
    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>Whether the last load failed.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Whether there is nothing to show after loading.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Connections.Count == 0;

    /// <summary>Whether connections exist but none matches the filter.</summary>
    public bool HasNoMatch => Connections.Count > 0 && Groups.Count == 0;

    /// <summary>Whether the connection form is open.</summary>
    public bool IsEditing => Editor is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Empty-state text.</summary>
    public string EmptyText => Strings.ConnectionsEmpty;

    /// <summary>Loading text.</summary>
    public string LoadingText => Strings.ConnectionsLoading;

    /// <summary>Filter hint.</summary>
    public string FilterText => Strings.ConnectionsFilter;

    /// <summary>No-match text.</summary>
    public string NoMatchText => Strings.ConnectionsNoMatch;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => RefreshCommand.ExecuteAsync(null);

    partial void OnFilterChanged(string value) => RebuildGroups();

    /// <summary>Reloads the profiles.</summary>
    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task RefreshAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var result = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(
                uc => uc.ExecuteAsync(CancellationToken.None));

            Connections.Clear();
            if (result.IsFailure)
            {
                ErrorMessage = Strings.Format(Strings.ConnectionsLoadFailed, Messages.Translate(result.Error.Message));
                return;
            }

            foreach (var dto in result.Value)
            {
                Connections.Add(new ConnectionItemViewModel(dto, this));
            }

            if (!_watching)
            {
                _watching = true;
                workspaces.Workspaces.CollectionChanged += (_, _) => RefreshOpenFlags();
            }

            RefreshOpenFlags();
        }
        finally
        {
            IsLoading = false;
            RebuildGroups();
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Opens the new-connection form.</summary>
    [RelayCommand]
    private Task NewConnectionAsync() => OpenEditorAsync(null);

    internal Task EditAsync(ConnectionItemViewModel item) => OpenEditorAsync(item.Profile);

    internal async Task DuplicateAsync(ConnectionItemViewModel item)
    {
        var result = await useCases.RunAsync<IDuplicateConnectionUseCase, Result<ConnectionProfileDto>>(
            uc => uc.ExecuteAsync(item.Id, Strings.Format(Strings.ConnectionsCopyName, item.Name), CancellationToken.None));
        if (result.IsFailure)
        {
            item.ShowError(Strings.Format(Strings.ConnectionsDuplicateFailed, Messages.Translate(result.Error.Message)));
            return;
        }

        await RefreshCommand.ExecuteAsync(null);
    }

    internal async Task DeleteAsync(ConnectionItemViewModel item)
    {
        var result = await useCases.RunAsync<IDeleteConnectionUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(item.Id, CancellationToken.None));
        if (result.IsFailure)
        {
            item.ShowError(Strings.Format(Strings.ConnectionsDeleteFailed, Messages.Translate(result.Error.Message)));
            return;
        }

        await RefreshCommand.ExecuteAsync(null);
    }

    internal async Task TestAsync(ConnectionItemViewModel item)
    {
        item.Status = Strings.ConnectionsTesting;
        item.StatusIsError = false;
        item.IsTesting = true;
        Result<ConnectionTestDto> result;
        try
        {
            result = await useCases.RunAsync<ITestConnectionUseCase, Result<ConnectionTestDto>>(
                uc => uc.ExecuteAsync(item.Id, CancellationToken.None));
        }
        finally
        {
            item.IsTesting = false;
        }

        if (result.IsSuccess && result.Value.Succeeded)
        {
            item.Status = Strings.ConnectionsTestSucceeded;
            return;
        }

        item.ShowError(Strings.Format(Strings.ConnectionsTestFailed, result.IsSuccess ? result.Value.ErrorMessage : Messages.Translate(result.Error.Message)));
    }

    /// <summary>The connections the panel does not show.</summary>
    internal async Task<IReadOnlyList<Guid>> LoadHiddenAsync()
    {
        var read = await useCases.RunAsync<IAppearanceUseCases, Result<IReadOnlyList<Guid>>>(uc => uc.GetHiddenConnectionsAsync(CancellationToken.None));
        return read.IsSuccess ? read.Value : [];
    }

    /// <summary>Remembers the connections the panel does not show.</summary>
    internal Task SaveHiddenAsync(IReadOnlyList<Guid> ids) =>
        useCases.RunAsync<IAppearanceUseCases, Result<Unit>>(uc => uc.SaveHiddenConnectionsAsync(ids, CancellationToken.None));

    internal async Task<IReadOnlyList<string>> LoadGroupsAsync()
    {
        var read = await useCases.RunAsync<IAppearanceUseCases, Result<IReadOnlyList<string>>>(uc => uc.GetGroupsAsync(CancellationToken.None));
        return read.IsSuccess ? read.Value : [];
    }

    internal Task SaveGroupsAsync(IReadOnlyList<string> groups) =>
        useCases.RunAsync<IAppearanceUseCases, Result<Unit>>(uc => uc.SaveGroupsAsync(groups, CancellationToken.None));

    internal async Task<IReadOnlyList<string>> LoadHiddenGroupsAsync()
    {
        var read = await useCases.RunAsync<IAppearanceUseCases, Result<IReadOnlyList<string>>>(uc => uc.GetHiddenGroupsAsync(CancellationToken.None));
        return read.IsSuccess ? read.Value : [];
    }

    internal Task SaveHiddenGroupsAsync(IReadOnlyList<string> groups) =>
        useCases.RunAsync<IAppearanceUseCases, Result<Unit>>(uc => uc.SaveHiddenGroupsAsync(groups, CancellationToken.None));

    /// <summary>Moves connections to a group and reads the list again; returns the first failure.</summary>
    internal async Task<string?> MoveToGroupAsync(IReadOnlyList<Guid> ids, string group)
    {
        string? failure = null;
        foreach (var id in ids)
        {
            var moved = await useCases.RunAsync<ISetConnectionGroupUseCase, Result<Unit>>(uc => uc.ExecuteAsync(id, group, CancellationToken.None));
            if (moved.IsFailure)
            {
                failure = Messages.Translate(moved.Error.Message);
                break;
            }
        }

        await RefreshCommand.ExecuteAsync(null);
        return failure;
    }

    internal async Task<string?> RenameAsync(Guid id, string name)
    {
        var renamed = await useCases.RunAsync<IRenameConnectionUseCase, Result<Unit>>(uc => uc.ExecuteAsync(id, name, CancellationToken.None));
        await RefreshCommand.ExecuteAsync(null);
        return renamed.IsFailure ? Messages.Translate(renamed.Error.Message) : null;
    }

    internal Task<IReadOnlyList<ConnectorDto>> ListConnectorsAsync() =>
        useCases.RunAsync<IListConnectorsUseCase, IReadOnlyList<ConnectorDto>>(uc => Task.FromResult(uc.Execute()));

    internal async Task OpenAsync(ConnectionItemViewModel item, bool forceNew, bool activate = true)
    {
        item.Status = null;
        if (!forceNew && workspaces.FirstOf(item.Id) is { } existing)
        {
            workspaces.Activate(existing);
            item.StatusIsError = false;
            item.Status = Strings.ConnectionsAlreadyOpen;
            return;
        }

        var opened = await OpenWorkspaceAsync(item.Profile, null, activate);
        if (opened.IsFailure)
        {
            item.ShowError(Strings.Format(Strings.ConnectionsOpenFailed, ErrorTexts.Describe(opened.Error.Code, opened.Error.Message)));
        }
    }

    /// <summary>
    /// Opens, without leaving the page, the session of another database of a connection's server (ADR-MDA-072), or
    /// gives the one already open.
    /// </summary>
    internal async Task<Result<SessionWorkspaceViewModel>> OpenDatabaseAsync(Guid connectionId, string database)
    {
        if (workspaces.FirstOf(connectionId, database) is { } existing)
        {
            return existing;
        }

        return Connections.FirstOrDefault(c => c.Id == connectionId) is { } item
            ? await OpenWorkspaceAsync(item.Profile, database, activate: false)
            : Error.NotFound("connection.not_found", Strings.ExplorerConnectionGone);
    }

    /// <summary>Opens a session of a connection for a page that needs it; the page on screen stays.</summary>
    /// <param name="profile">The connection, as it was when the page got it.</param>
    /// <param name="database">The database besides the connection's own, or null (ADR-MDA-072).</param>
    internal Task<Result<SessionWorkspaceViewModel>> OpenInBackgroundAsync(ConnectionProfileDto profile, string? database) =>
        OpenWorkspaceAsync(Connections.FirstOrDefault(c => c.Id == profile.Id)?.Profile ?? profile, database, activate: false);

    private async Task<Result<SessionWorkspaceViewModel>> OpenWorkspaceAsync(ConnectionProfileDto profile, string? database, bool activate)
    {
        var result = await useCases.RunAsync<IOpenSessionUseCase, Result<SessionDescriptor>>(
            uc => uc.ExecuteAsync(profile.Id, database, CancellationToken.None));
        if (result.IsFailure)
        {
            return result.Error;
        }

        var opened = database is null ? profile : profile with { DatabaseOrCatalog = database };
        var workspace = new SessionWorkspaceViewModel(useCases, workspaces, result.Value, opened, documents, scripts, splitter, dialects, completion, simpleSelect, lineBreaker, formatter, snippets, parameters)
        {
            OpenedDatabase = database,
        };
        var connector = (await ListConnectorsAsync()).FirstOrDefault(c => c.Id == profile.ConnectorId);
        workspace.Layout = new ExplorerLayout(connector?.HasSchemas == true, connector?.SchemaFolders ?? []);
        var sessionId = workspace.Session.SessionId.Value;
        workspace.ItemWrites = await useCases.RunAsync<IItemWriteSupportUseCase, ItemWriteSupportDto>(
            uc => Task.FromResult(uc.Execute(sessionId)));
        if (snippets is not null)
        {
            await snippets.EnsureLoadedAsync();
        }

        await workspace.RestoreDraftsAsync();
        workspaces.Open(workspace, activate);
        return workspace;
    }

    /// <summary>Asks where, creates an empty database file there and opens the form of a connection to it.</summary>
    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task NewDatabaseAsync(string connectorId)
    {
        var extension = await useCases.RunAsync<ICreateLocalDatabaseUseCase, string?>(uc => Task.FromResult(uc.ExtensionOf(connectorId)));
        if (extension is null || await files.PickNewDatabaseFileAsync(extension) is not { } path)
        {
            return;
        }

        var created = await useCases.RunAsync<ICreateLocalDatabaseUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(connectorId, path, CancellationToken.None));
        if (created.IsFailure)
        {
            UserNotices.Post(true, Strings.Format(Strings.NewDatabaseFailed, ErrorTexts.Describe(created.Error.Code, created.Error.Message)));
            return;
        }

        UserNotices.Post(false, Strings.Format(Strings.NewDatabaseCreated, path));
        await OpenEditorAsync(null);
        if (Editor is { } editor)
        {
            editor.SelectedConnector = editor.Connectors.FirstOrDefault(c => c.Value == connectorId);
            editor.Endpoint = path;
            editor.Name = Path.GetFileNameWithoutExtension(path);
            editor.ShowTypeStep = false;
        }
    }

    private async Task OpenEditorAsync(ConnectionProfileDto? existing)
    {
        var editor = new ConnectionEditorViewModel(useCases, files, OnSavedAsync, () => Editor = null, existing);
        Editor = editor;
        await editor.InitializeAsync();
    }

    private async Task OnSavedAsync(ConnectionProfileDto saved)
    {
        // The list is current before the form closes: closing it shows the list.
        await RefreshCommand.ExecuteAsync(null);
        Editor = null;
    }

    private void RebuildGroups()
    {
        var filter = Filter.Trim();
        Groups.Clear();
        var matches = Connections.Where(c => filter.Length == 0 || c.Matches(filter));
        foreach (var group in matches
            .GroupBy(c => c.Group ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key.Length == 0)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            Groups.Add(new ConnectionGroupViewModel(group.Key.Length == 0 ? Strings.ConnectionsUngrouped : group.First().Group!, [.. group]));
        }

        OnPropertyChanged(nameof(HasNoMatch));
    }
}

/// <summary>A group of connections in the list.</summary>
/// <param name="Header">Group name, or the "ungrouped" label.</param>
/// <param name="Items">Connections of the group, by name.</param>
public sealed record ConnectionGroupViewModel(string Header, IReadOnlyList<ConnectionItemViewModel> Items);

/// <summary>One saved connection in the list.</summary>
public sealed partial class ConnectionItemViewModel : ViewModelBase
{
    private readonly ConnectionsViewModel _owner;

    internal ConnectionItemViewModel(ConnectionProfileDto dto, ConnectionsViewModel owner)
    {
        Profile = dto;
        _owner = owner;
    }

    /// <summary>The profile.</summary>
    public ConnectionProfileDto Profile { get; }

    /// <summary>Profile identifier.</summary>
    public Guid Id => Profile.Id;

    /// <summary>Display name.</summary>
    public string Name => Profile.Name;

    /// <summary>Group, if any.</summary>
    public string? Group => Profile.Group;

    /// <summary>Connector and endpoint, e.g. <c>sqlite · C:/data/app.db</c>.</summary>
    public string Details => $"{Profile.ConnectorId} · {Profile.Endpoint}";

    /// <summary>Environment name.</summary>
    public string Environment => Profile.Environment;

    /// <summary>Localized environment name (RF-MDA-002).</summary>
    public string EnvironmentLabel => EnvironmentLabels.Label(Profile.Environment);

    /// <summary>Whether the environment is production.</summary>
    public bool IsProduction => EnvironmentLabels.IsProduction(Profile.Environment);

    /// <summary>Whether the environment is staging.</summary>
    public bool IsStaging => EnvironmentLabels.IsStaging(Profile.Environment);

    /// <summary>Whether the environment is for development.</summary>
    public bool IsDevelopment => EnvironmentLabels.IsDevelopment(Profile.Environment);

    /// <summary>Whether the profile is read-only.</summary>
    public bool ReadOnly => Profile.ReadOnly;

    /// <summary>Text of the delete confirmation, naming the target (RF-MDA-014).</summary>
    public string DeleteConfirmText => Strings.Format(Strings.ConnectionsDeleteConfirm, Name, EnvironmentLabel);

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Read-only badge text.</summary>
    public string ReadOnlyText => Strings.ConnectionsReadOnly;

    /// <summary>Test button text.</summary>
    public string TestText => Strings.ConnectionsTest;

    /// <summary>Open button text.</summary>
    public string OpenText => Strings.ConnectionsOpen;

    /// <summary>New-session button text.</summary>
    public string NewSessionText => Strings.ConnectionsNewSession;

    /// <summary>Edit button text.</summary>
    public string EditText => Strings.ConnectionsEdit;

    /// <summary>Duplicate button text.</summary>
    public string DuplicateText => Strings.ConnectionsDuplicate;

    /// <summary>Delete button text.</summary>
    public string DeleteText => Strings.ConnectionsDelete;

    /// <summary>Cancel button text.</summary>
    public string CancelText => Strings.EditorCancel;
#pragma warning restore CA1822

    /// <summary>Result of the last test or action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> reports a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a connection test is running (shows the progress indicator).</summary>
    [ObservableProperty]
    private bool _isTesting;

    /// <summary>Whether the connection already has an open session (the page then offers "new session").</summary>
    [ObservableProperty]
    private bool _hasOpenSession;

    /// <summary>Whether the delete confirmation is shown.</summary>
    [ObservableProperty]
    private bool _isConfirmingDelete;

    /// <summary>Whether <see cref="Status"/> is set.</summary>
    public bool HasStatus => Status is not null;

    internal bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || (Group?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ?? false)
        || Profile.ConnectorId.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Profile.Endpoint.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || EnvironmentLabel.Contains(filter, StringComparison.CurrentCultureIgnoreCase);

    internal void ShowError(string message)
    {
        StatusIsError = true;
        Status = message;
        UserNotices.Post(true, message);
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task TestAsync() => _owner.TestAsync(this);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task OpenAsync() => _owner.OpenAsync(this, forceNew: false);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task OpenNewAsync() => _owner.OpenAsync(this, forceNew: true);

    [RelayCommand]
    private Task EditAsync() => _owner.EditAsync(this);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task DuplicateAsync() => _owner.DuplicateAsync(this);

    /// <summary>Asks for confirmation; nothing is deleted yet.</summary>
    [RelayCommand]
    private void Delete()
    {
        Status = null;
        IsConfirmingDelete = true;
    }

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task ConfirmDeleteAsync()
    {
        IsConfirmingDelete = false;
        await _owner.DeleteAsync(this);
    }
}
