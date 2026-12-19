using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Lists saved connection profiles.</summary>
public sealed partial class ConnectionsViewModel(IUseCaseRunner useCases) : PageViewModel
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
    private string? _errorMessage;

    /// <summary>Whether the last load failed.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Whether there is nothing to show after loading.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Connections.Count == 0;

    /// <summary>Empty-state text.</summary>
    public string EmptyText => Strings.ConnectionsEmpty;

    /// <summary>Refresh button text.</summary>
    public string RefreshText => Strings.ConnectionsRefresh;

    /// <summary>Loading text.</summary>
    public string LoadingText => Strings.ConnectionsLoading;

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
                Connections.Add(new ConnectionItemViewModel(dto));
            }
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }
}

/// <summary>One row of the connection list.</summary>
public sealed class ConnectionItemViewModel(ConnectionProfileDto dto) : ViewModelBase
{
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

    /// <summary>Read-only badge text.</summary>
    public string ReadOnlyText => Strings.ConnectionsReadOnly;
}
