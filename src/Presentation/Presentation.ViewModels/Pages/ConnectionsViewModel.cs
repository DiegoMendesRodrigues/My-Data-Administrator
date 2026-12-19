using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Saved connections: create, test and open sessions (RF-MDA-001, CA-MDA-001, CA-MDA-002).</summary>
public sealed partial class ConnectionsViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces, IFileDialogService files)
    : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavConnections;

    /// <summary>Saved profiles, ordered by name.</summary>
    public ObservableCollection<ConnectionItemViewModel> Connections { get; } = [];

    /// <summary>Whether a load is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    /// <summary>Message of the last failed load, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string? _errorMessage;

    /// <summary>The new-connection form while it is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ConnectionEditorViewModel? _editor;

    /// <summary>Whether the last load failed.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Whether there is nothing to show after loading.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Connections.Count == 0;

    /// <summary>Whether the new-connection form is open.</summary>
    public bool IsEditing => Editor is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Empty-state text.</summary>
    public string EmptyText => Strings.ConnectionsEmpty;

    /// <summary>Refresh button text.</summary>
    public string RefreshText => Strings.ConnectionsRefresh;

    /// <summary>Loading text.</summary>
    public string LoadingText => Strings.ConnectionsLoading;

    /// <summary>New connection button text.</summary>
    public string NewText => Strings.ConnectionsNew;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => RefreshCommand.ExecuteAsync(null);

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
                ErrorMessage = Strings.Format(Strings.ConnectionsLoadFailed, result.Error.Message);
                return;
            }

            foreach (var dto in result.Value)
            {
                Connections.Add(new ConnectionItemViewModel(dto, TestAsync, OpenAsync));
            }
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Opens the new-connection form.</summary>
    [RelayCommand]
    private async Task NewConnectionAsync()
    {
        var editor = new ConnectionEditorViewModel(useCases, files, OnSavedAsync, () => Editor = null);
        Editor = editor;
        await editor.InitializeAsync();
    }

    private async Task OnSavedAsync(ConnectionProfileDto saved)
    {
        Editor = null;
        await RefreshCommand.ExecuteAsync(null);
    }

    private async Task TestAsync(ConnectionItemViewModel item)
    {
        item.Status = Strings.ConnectionsTesting;
        item.StatusIsError = false;
        var result = await useCases.RunAsync<ITestConnectionUseCase, Result<ConnectionTestDto>>(
            uc => uc.ExecuteAsync(item.Id, CancellationToken.None));

        if (result.IsSuccess && result.Value.Succeeded)
        {
            var test = result.Value;
            item.Status = Strings.Format(Strings.ConnectionsTestSucceeded, test.ServerIdentity, test.ServerVersion, test.LatencyMilliseconds);
            return;
        }

        item.StatusIsError = true;
        item.Status = Strings.Format(Strings.ConnectionsTestFailed, result.IsSuccess ? result.Value.ErrorMessage : result.Error.Message);
    }

    private async Task OpenAsync(ConnectionItemViewModel item)
    {
        item.Status = null;
        var result = await useCases.RunAsync<IOpenSessionUseCase, Result<SessionDescriptor>>(
            uc => uc.ExecuteAsync(item.Id, CancellationToken.None));

        if (result.IsFailure)
        {
            item.StatusIsError = true;
            item.Status = Strings.Format(Strings.ConnectionsOpenFailed, result.Error.Message);
            return;
        }

        workspaces.Open(new SessionWorkspaceViewModel(useCases, workspaces, result.Value, item.Profile));
    }
}

/// <summary>One saved connection in the list.</summary>
public sealed partial class ConnectionItemViewModel(
    ConnectionProfileDto dto,
    Func<ConnectionItemViewModel, Task> test,
    Func<ConnectionItemViewModel, Task> open) : ViewModelBase
{
    /// <summary>The profile.</summary>
    public ConnectionProfileDto Profile => dto;

    /// <summary>Profile identifier.</summary>
    public Guid Id => dto.Id;

    /// <summary>Display name.</summary>
    public string Name => dto.Name;

    /// <summary>Connector and endpoint, e.g. <c>sqlite · C:/data/app.db</c>.</summary>
    public string Details => $"{dto.ConnectorId} · {dto.Endpoint}";

    /// <summary>Environment name.</summary>
    public string Environment => dto.Environment;

    /// <summary>Whether the profile is read-only.</summary>
    public bool ReadOnly => dto.ReadOnly;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Read-only badge text.</summary>
    public string ReadOnlyText => Strings.ConnectionsReadOnly;

    /// <summary>Test button text.</summary>
    public string TestText => Strings.ConnectionsTest;

    /// <summary>Open button text.</summary>
    public string OpenText => Strings.ConnectionsOpen;
#pragma warning restore CA1822

    /// <summary>Result of the last test or open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> reports a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether <see cref="Status"/> is set.</summary>
    public bool HasStatus => Status is not null;

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task TestAsync() => test(this);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task OpenAsync() => open(this);
}
