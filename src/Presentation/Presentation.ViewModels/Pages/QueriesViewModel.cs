using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One line of the list of costly queries or of index findings.</summary>
/// <param name="Text">The text the server gave (query or index name).</param>
/// <param name="Detail">The numbers or the explanation, formatted.</param>
public sealed record QueryRow(string Text, string Detail);

/// <summary>
/// The Queries page (RF-MDA-052, ADR-MDA-044): the costliest statements by the server's own statistics, the plan of one
/// statement (never run) and the index findings the server backs with evidence.
/// </summary>
public sealed partial class QueriesViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavQueries;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The costliest statements.</summary>
    public ObservableCollection<QueryRow> TopQueries { get; } = [];

    /// <summary>The index findings.</summary>
    public ObservableCollection<QueryRow> IndexFindings { get; } = [];

    /// <summary>The plan of the explained statement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    private PlanViewModel? _plan;

    /// <summary>Whether there is a plan to show.</summary>
    public bool HasPlan => Plan is not null;

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand), nameof(ExplainCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The statement to explain.</summary>
    [ObservableProperty]
    private string _statement = string.Empty;

    /// <summary>Whether a read is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand), nameof(ExplainCommand))]
    private bool _isBusy;

    /// <summary>The message about the last read (error, note or how the numbers were measured).</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>The message about the plan.</summary>
    [ObservableProperty]
    private string? _planStatus;

    /// <summary>The message about the index findings.</summary>
    [ObservableProperty]
    private string? _indexStatus;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.QueriesIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Top queries heading.</summary>
    public string TopText => Strings.QueriesTop;

    /// <summary>Plan heading.</summary>
    public string PlanText => Strings.QueriesPlan;

    /// <summary>Index heading.</summary>
    public string IndexesText => Strings.QueriesIndexes;

    /// <summary>Load button.</summary>
    public string LoadText => Strings.QueriesLoad;

    /// <summary>Explain button.</summary>
    public string ExplainText => Strings.QueriesExplain;

    /// <summary>Hint under the statement box.</summary>
    public string StatementHint => Strings.QueriesStatementHint;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        Connection ??= Connections.FirstOrDefault();
        if (Connection is null)
        {
            Status = Strings.QueriesNeedConnection;
        }

        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        if (Connection == workspace)
        {
            Connection = null;
        }
    }

    partial void OnConnectionChanged(SessionWorkspaceViewModel? value)
    {
        Plan = null;
        PlanStatus = null;
    }

    internal static string Describe(Error error) =>
        error.Category == ErrorCategory.Authorization ? Strings.QueriesNoPermission : Messages.Translate(error.Message);

    private bool CanRun() => Connection is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task LoadAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var id = connection.Session.SessionId.Value;
            var top = await useCases.RunAsync<IQueryAnalysisUseCases, Result<TopQueriesDto>>(uc => uc.ListTopQueriesAsync(id, CancellationToken.None));
            TopQueries.Clear();
            if (top.IsSuccess)
            {
                foreach (var item in top.Value.Items)
                {
                    TopQueries.Add(new QueryRow(item.QueryText, Strings.Format(Strings.QueriesCalls, item.Calls?.ToString(CultureInfo.CurrentCulture) ?? "?")
                        + ", " + Strings.Format(Strings.QueriesTotalMean, Number(item.TotalMilliseconds), Number(item.MeanMilliseconds))));
                }

                Status = top.Value.Items.Count == 0
                    ? Strings.QueriesNoItems
                    : Strings.Format(Strings.QueriesCumulative, top.Value.CollectedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
            }
            else
            {
                // A user without the permission is expected on hosted servers: said on the page, without a window.
                Status = Describe(top.Error!);
                if (top.Error!.Category != ErrorCategory.Authorization)
                {
                    UserNotices.Post(true, Status);
                }
            }

            var indexes = await useCases.RunAsync<IQueryAnalysisUseCases, Result<IndexFindingsDto>>(uc => uc.ListIndexFindingsAsync(id, CancellationToken.None));
            IndexFindings.Clear();
            if (indexes.IsSuccess)
            {
                foreach (var item in indexes.Value.Items)
                {
                    IndexFindings.Add(new QueryRow(
                        item.ObjectName,
                        (item.Kind == "missing" ? "missing" : "unused") + (item.Detail is null ? string.Empty : ", " + item.Detail)
                        + (item.Evidence is { } e ? ", " + Strings.Format(Strings.QueriesEvidence, Number(e)) : string.Empty)));
                }

                IndexStatus = indexes.Value.Items.Count == 0 ? Strings.QueriesNoItems : null;
            }
            else
            {
                IndexStatus = Describe(indexes.Error!);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ExplainAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var request = new ExplainRequest(connection.Session.SessionId.Value, Statement);
            var plan = await useCases.RunAsync<IQueryAnalysisUseCases, Result<PlanTreeDto>>(uc => uc.ExplainTreeAsync(request, CancellationToken.None));
            if (Connection != connection)
            {
                return;
            }

            var statement = Statement;
            var session = connection.Session.SessionId.Value;
            var measurement = new PlanMeasurement(
                statement.Trim(),
                (token, cancel) => useCases.RunAsync<IQueryAnalysisUseCases, Result<MeasuredPlanDto>>(
                    uc => uc.MeasureAsync(new MeasurePlanRequest(session, statement, token), cancel)),
                measured => Plan = new PlanViewModel(measured, connection.PlanShelf));
            Plan = plan.IsSuccess ? new PlanViewModel(plan.Value, connection.PlanShelf, measurement) : null;
            PlanStatus = plan.IsSuccess ? null
                : plan.Error!.Code == "monitor.unsupported" ? Strings.PlanUnsupported
                : ErrorTexts.Describe(plan.Error.Code, plan.Error.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Number(double? value) => value is { } v ? v.ToString("0.##", CultureInfo.CurrentCulture) : "?";
}
