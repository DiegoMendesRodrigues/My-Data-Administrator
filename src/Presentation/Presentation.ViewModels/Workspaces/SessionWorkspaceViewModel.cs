using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// One open session: object explorer, SQL text and results (EFT stage 1 vertical flow). The SQL
/// box is a plain text editor until ADR-MDA-001 chooses the editor component.
/// </summary>
public sealed partial class SessionWorkspaceViewModel : PageViewModel
{
    private const int MetadataPageSize = 1000;

    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _host;
    private bool _metadataLoaded;

    /// <summary>Creates the workspace of an open session.</summary>
    public SessionWorkspaceViewModel(
        IUseCaseRunner useCases,
        WorkspaceHost host,
        SessionDescriptor session,
        ConnectionProfileDto profile)
    {
        _useCases = useCases;
        _host = host;
        Session = session;
        Profile = profile;
    }

    /// <summary>The open session.</summary>
    public SessionDescriptor Session { get; }

    /// <summary>The connection profile.</summary>
    public ConnectionProfileDto Profile { get; }

    /// <inheritdoc />
    public override string Title => Profile.Name;

    /// <summary>Server identity, version and environment.</summary>
    public string Subtitle => $"{Profile.ConnectorId} · {Session.ServerIdentity} {Session.ServerVersion} · {Profile.Environment}";

    /// <summary>Whether the connection is read-only.</summary>
    public bool IsReadOnly => Profile.ReadOnly;

    /// <summary>Top-level objects (schemas, catalogs...).</summary>
    public ObservableCollection<MetadataNodeViewModel> Objects { get; } = [];

    /// <summary>Result sets of the last execution.</summary>
    public ObservableCollection<ResultGridViewModel> Results { get; } = [];

    /// <summary>SQL to run.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteCommand))]
    private string _sql = string.Empty;

    /// <summary>Selected result set.</summary>
    [ObservableProperty]
    private ResultGridViewModel? _selectedResult;

    /// <summary>Outcome of the last execution.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> reports a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Metadata load error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMetadataError))]
    private string? _metadataError;

    /// <summary>Whether a statement is running.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>Whether <see cref="Status"/> is set.</summary>
    public bool HasStatus => Status is not null;

    /// <summary>Whether <see cref="MetadataError"/> is set.</summary>
    public bool HasMetadataError => MetadataError is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label.</summary>
    public string ObjectsText => Strings.WorkspaceObjects;

    /// <summary>Label.</summary>
    public string SqlHintText => Strings.WorkspaceSqlHint;

    /// <summary>Label.</summary>
    public string ExecuteText => Strings.WorkspaceExecute;

    /// <summary>Label.</summary>
    public string CancelText => Strings.WorkspaceCancel;

    /// <summary>Label.</summary>
    public string CloseText => Strings.WorkspaceClose;

    /// <summary>Label.</summary>
    public string ReadOnlyText => Strings.WorkspaceReadOnly;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        if (_metadataLoaded)
        {
            return;
        }

        _metadataLoaded = true;
        var roots = await LoadChildrenAsync(null);
        foreach (var node in roots)
        {
            Objects.Add(node);
        }
    }

    /// <summary>Loads the children of <paramref name="parent"/> (or the roots).</summary>
    internal async Task<IReadOnlyList<MetadataNodeViewModel>> LoadChildrenAsync(MetadataNodeViewModel? parent)
    {
        var query = new MetadataQuery(parent?.Object.Id, null, null, MetadataPageSize, null);
        var result = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, query, CancellationToken.None));

        if (result.IsFailure)
        {
            MetadataError = Strings.Format(Strings.WorkspaceMetadataFailed, result.Error.Message);
            return [];
        }

        MetadataError = null;
        return [.. result.Value.Select(o => new MetadataNodeViewModel(this, o))];
    }

    private bool CanExecute() => !string.IsNullOrWhiteSpace(Sql);

    [RelayCommand(CanExecute = nameof(CanExecute), IncludeCancelCommand = true, AllowConcurrentExecutions = false)]
    private async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        IsRunning = true;
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        Results.Clear();
        try
        {
            var request = new QueryExecutionRequest(
                Session.SessionId.Value, Sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>());
            var result = await _useCases.RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(
                uc => uc.ExecuteAsync(request, null, cancellationToken));

            if (result.IsCancelled)
            {
                Status = Strings.WorkspaceCancelled;
                return;
            }

            if (result.IsFailure || !result.Value.Succeeded)
            {
                StatusIsError = true;
                Status = Strings.Format(Strings.WorkspaceFailed, result.IsFailure ? result.Error.Message : result.Value.ErrorMessage);
                return;
            }

            var summary = result.Value;
            for (var i = 0; i < summary.ResultPages.Count; i++)
            {
                Results.Add(new ResultGridViewModel(i + 1, summary.ResultPages[i]));
            }

            SelectedResult = Results.FirstOrDefault();
            Status = SelectedResult is { } first
                ? Strings.Format(Strings.WorkspaceRowsReturned, first.Rows.Count, summary.DurationMilliseconds)
                : summary.RowsAffected is { } affected
                    ? Strings.Format(Strings.WorkspaceRowsAffected, affected, summary.DurationMilliseconds)
                    : Strings.Format(Strings.WorkspaceCompleted, summary.DurationMilliseconds);
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task CloseAsync()
    {
        if (ExecuteCommand.IsRunning)
        {
            ExecuteCommand.Cancel();
        }

        var result = await _useCases.RunAsync<ICloseSessionUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, CancellationToken.None));

        // A session that is already gone (closed elsewhere or failed) still leaves the workspace.
        if (result.IsFailure && result.Error.Category != ErrorCategory.NotFound)
        {
            StatusIsError = true;
            Status = Strings.Format(Strings.WorkspaceCloseFailed, result.Error.Message);
            return;
        }

        _host.Close(this);
    }
}
