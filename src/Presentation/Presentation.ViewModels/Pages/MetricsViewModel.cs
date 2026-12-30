using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One chart of the Monitoring page: a metric with its latest value, change and how it was measured.</summary>
/// <param name="Title">Name of the metric.</param>
/// <param name="LatestText">The latest value, formatted.</param>
/// <param name="ChangeText">The change in the window, formatted, or empty.</param>
/// <param name="GranularityText">How the number was measured.</param>
/// <param name="Points">The points of the chart.</param>
public sealed record MetricCard(string Title, string LatestText, string ChangeText, string GranularityText, IReadOnlyList<MetricPointDto> Points)
{
    /// <summary>Unit of the values.</summary>
    public string Unit { get; init; } = "count";

    /// <summary>What the metric means and what deserves attention.</summary>
    public string Help { get; init; } = string.Empty;

    /// <summary>Minimum, average and maximum of the period.</summary>
    public string Summary { get; init; } = string.Empty;
}

/// <summary>
/// The Monitoring page (RF-MDA-051, ADR-MDA-043): the counters of the server over time as line charts, with the latest value and
/// how each was measured. When there is nothing to show the page says why.
/// </summary>
public sealed partial class MetricsViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private int _refresh;

    /// <inheritdoc />
    public override string Title => Strings.NavMetrics;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The periods the user can pick.</summary>
    public ObservableCollection<ChoiceItem> Windows { get; } =
    [
        new("15m", Strings.MetricsWindow15m),
        new("1h", Strings.MetricsWindow1h),
        new("6h", Strings.MetricsWindow6h),
        new("24h", Strings.MetricsWindow24h),
        new("7d", Strings.MetricsWindow7d),
    ];

    /// <summary>The charts.</summary>
    public ObservableCollection<MetricCard> Cards { get; } = [];

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CollectNowCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The period shown.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedWindow;

    /// <summary>Whether a read is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CollectNowCommand))]
    private bool _isBusy;

    /// <summary>Why there is nothing to show, when that is so.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyText))]
    private string? _emptyText;

    /// <summary>Whether the page explains an empty state.</summary>
    public bool HasEmptyText => !string.IsNullOrEmpty(EmptyText);

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.MetricsIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Label of the period list.</summary>
    public string WindowLabel => Strings.MetricsWindow;

    /// <summary>Refresh button.</summary>
    public string RefreshText => Strings.MonitorRefresh;

    /// <summary>Collect-now button.</summary>
    public string CollectNowText => Strings.MetricsCollectNow;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        SelectedWindow ??= Windows[1];
        Connection ??= Connections.FirstOrDefault();
        await RefreshAsync();
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        if (Connection == workspace)
        {
            Connection = null;
        }
    }

    partial void OnConnectionChanged(SessionWorkspaceViewModel? value) => _ = RefreshAsync();

    partial void OnSelectedWindowChanged(ChoiceItem? value) => _ = RefreshAsync();

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        var refresh = ++_refresh;
        if (Connection is not { } connection)
        {
            Cards.Clear();
            EmptyText = Strings.MetricsNeedConnection;
            return;
        }

        IsBusy = true;
        try
        {
            var id = connection.Session.SessionId.Value;
            var window = WindowOf(SelectedWindow?.Value);
            var result = await useCases.RunAsync<IMetricsUseCases, Result<MetricsReportDto>>(uc => uc.GetReportAsync(id, window, CancellationToken.None));
            if (refresh != _refresh)
            {
                return; // The connection or the window changed meanwhile.
            }

            Cards.Clear();
            if (result.IsFailure)
            {
                EmptyText = Messages.Translate(result.Error!.Message);
                return;
            }

            foreach (var series in result.Value.Series)
            {
                Cards.Add(ToCard(series));
            }

            EmptyText = result.Value.EmptyReason switch
            {
                "unsupported" => Strings.MetricsUnsupported,
                "no_samples" => Strings.MetricsNoSamples,
                _ => null,
            };
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRefresh() => Connection is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task CollectNowAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        var id = connection.Session.SessionId.Value;
        await useCases.RunAsync<IMetricsUseCases, Result<int>>(uc => uc.CollectAsync(id, CancellationToken.None));
        await RefreshAsync();
    }

    private static TimeSpan WindowOf(string? key) => key switch
    {
        "15m" => TimeSpan.FromMinutes(15),
        "6h" => TimeSpan.FromHours(6),
        "24h" => TimeSpan.FromHours(24),
        "7d" => TimeSpan.FromDays(7),
        _ => TimeSpan.FromHours(1),
    };

    private static MetricCard ToCard(MetricSeriesDto series) => new(
        series.Metric switch
        {
            MetricNames.Connections => Strings.MetricsConnections,
            MetricNames.ActiveSessions => Strings.MetricsActiveSessions,
            MetricNames.TransactionsPerSecond => Strings.MetricsTransactionsPerSecond,
            MetricNames.CacheHitRatio => Strings.MetricsCacheHitRatio,
            MetricNames.DatabaseSizeBytes => Strings.MetricsDatabaseSize,
            _ => series.Metric,
        },
        series.Latest is { } latest ? Strings.Format(Strings.MetricsLatest, Format(latest, series.Unit)) : string.Empty,
        series.Change is { } change && series.Points.Count > 1 ? Strings.Format(Strings.MetricsChange, (change >= 0 ? "+" : string.Empty) + Format(change, series.Unit)) : string.Empty,
        series.Granularity switch
        {
            MonitorGranularity.Cumulative => Strings.MetricsGranularityCumulative,
            MonitorGranularity.Sampled => Strings.MetricsGranularitySampled,
            _ => Strings.MetricsGranularityInstantaneous,
        },
        series.Points)
    {
        Unit = series.Unit,
        Help = series.Metric switch
        {
            MetricNames.Connections => Strings.MetricsHelpConnections,
            MetricNames.ActiveSessions => Strings.MetricsHelpActiveSessions,
            MetricNames.TransactionsPerSecond => Strings.MetricsHelpTransactions,
            MetricNames.CacheHitRatio => Strings.MetricsHelpCache,
            MetricNames.DatabaseSizeBytes => Strings.MetricsHelpSize,
            _ => string.Empty,
        },
        Summary = series.Points.Count == 0
            ? string.Empty
            : Strings.Format(
                Strings.MetricsSummary,
                Format(series.Points.Min(p => p.Value), series.Unit),
                Format(series.Points.Average(p => p.Value), series.Unit),
                Format(series.Points.Max(p => p.Value), series.Unit)),
    };

    /// <summary>Formats a value with its unit, for the culture of the user.</summary>
    public static string Format(double value, string unit) => unit switch
    {
        "percent" => value.ToString("0.0", CultureInfo.CurrentCulture) + " %",
        "per_second" => value.ToString("0.##", CultureInfo.CurrentCulture) + "/s",
        "bytes" => Bytes(value),
        _ => value.ToString("0.##", CultureInfo.CurrentCulture),
    };

    private static string Bytes(double value)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        var size = Math.Abs(value);
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return (value < 0 ? "-" : string.Empty) + size.ToString(unit == 0 ? "0" : "0.0", CultureInfo.CurrentCulture) + " " + units[unit];
    }
}
