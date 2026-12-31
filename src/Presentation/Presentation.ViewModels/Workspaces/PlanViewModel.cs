using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>How a plan view runs its statement to measure it, and where the measured plan goes.</summary>
internal sealed record PlanMeasurement(
    string Statement,
    Func<string?, CancellationToken, Task<Result<MeasuredPlanDto>>> Run,
    Action<PlanTreeDto> Show);

/// <summary>One step of a plan, as the tree shows it.</summary>
public sealed class PlanNodeViewModel
{
    internal PlanNodeViewModel(PlanNode node)
    {
        Node = node;
        Children = [.. node.Children.Select(c => new PlanNodeViewModel(c))];
    }

    internal PlanNode Node { get; }

    /// <summary>The steps below this one.</summary>
    public IReadOnlyList<PlanNodeViewModel> Children { get; }

    /// <summary>What the step does and on what.</summary>
    public string Title => PlanComparer.Title(Node);

    /// <summary>Estimated rows and cost, as far as the server gives them.</summary>
    public string Summary => string.Join(", ", new[]
    {
        Node.EstimatedRows is { } rows ? Strings.Format(Strings.PlanRows, Number(rows)) : null,
        Node.Cost is { } cost ? Strings.Format(Strings.PlanCost, Number(cost)) : null,
        Node.ActualRows is { } actual ? Strings.Format(Strings.PlanActualRows, Number(actual)) : null,
        Node.ActualMilliseconds is { } time ? Strings.Format(Strings.PlanActualTime, Number(time)) : null,
        Node.Loops is > 1 and { } loops ? Strings.Format(Strings.PlanActualLoops, Number(loops)) : null,
        IsMisestimated ? Strings.PlanMisestimated : null,
    }.Where(t => t is not null));

    // Ten times more or fewer rows than the server expected.
    internal bool IsMisestimated => Node is { EstimatedRows: { } expected, ActualRows: { } real }
        && (Math.Max(real, 1) / Math.Max(expected, 1) >= 10 || Math.Max(expected, 1) / Math.Max(real, 1) >= 10);

    /// <summary>Whether this step costs the most by itself.</summary>
    public bool IsCostliest { get; internal set; }

    /// <summary>Label of the costliest step.</summary>
    public string CostliestText => Strings.PlanCostliest;

    /// <summary>Whether the step shows its children.</summary>
    public bool IsExpanded { get; set; } = true;

    private static string Number(double value) => value.ToString("#,0.####", CultureInfo.CurrentCulture);
}

/// <summary>
/// The estimated plan of one statement (RF-MDA-052, ADR-MDA-066): the tree the server's answer was read into, and always the
/// answer itself. A plan that could not be read completely shows only the answer, never a partial tree.
/// </summary>
public sealed partial class PlanViewModel : ObservableObject
{
    private readonly PlanShelf _shelf;
    private readonly PlanMeasurement? _measurement;
    private string? _token;

    /// <summary>Whether this plan offers to run the statement and measure it (ADR-MDA-068).</summary>
    public bool CanMeasure => _measurement is not null;

    /// <summary>What is asked before the statement runs; <c>null</c> when nothing is being asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAsking))]
    private string? _question;

    /// <summary>Whether the question shows.</summary>
    public bool IsAsking => Question is not null;

    /// <summary>The statement that would run.</summary>
    public string? Statement => _measurement?.Statement;

    /// <summary>Why the measurement failed or was cancelled.</summary>
    [ObservableProperty]
    private string? _measureProblem;

    // The first click only asks; the second one, with the token, runs.
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task MeasureAsync(CancellationToken cancellationToken)
    {
        if (_measurement is not { } measurement)
        {
            return;
        }

        var token = _token;
        _token = null;
        Question = null;
        MeasureProblem = null;
        var result = await measurement.Run(token, cancellationToken);
        if (result.IsCancelled)
        {
            MeasureProblem = Strings.WorkspaceCancelled;
        }
        else if (result.IsFailure)
        {
            MeasureProblem = Strings.Format(Strings.WorkspaceFailed, ErrorTexts.Describe(result.Error!.Code, result.Error.Message));
        }
        else if (result.Value.Confirmation is { } needed)
        {
            _token = needed.Token;
            Question = needed.Production ? Strings.MeasureProduction + "\n" + Strings.MeasureQuestion : Strings.MeasureQuestion;
        }
        else
        {
            measurement.Show(result.Value.Plan!);
        }
    }

    [RelayCommand]
    private void Dismiss()
    {
        _token = null;
        Question = null;
    }

    internal PlanViewModel(PlanTreeDto plan, PlanShelf? shelf = null, PlanMeasurement? measurement = null)
    {
        _measurement = plan.CanMeasure ? measurement : null;
        _shelf = shelf ?? new PlanShelf();
        _shelf.Watch(this);
        Raw = plan.Raw;
        Measured = plan.Measured;
        Roots = plan.Root is null ? [] : [new PlanNodeViewModel(plan.Root)];
        Note = Strings.Format(plan.Root is null ? Strings.PlanNoTree : plan.Measured ? Strings.PlanMeasured : Strings.PlanOrigin, plan.Origin);
        _showRaw = plan.Root is null;
        MarkCostliest();
        _selected = Roots.Count > 0 ? Roots[0] : null;
    }

    internal void OnKept() => CompareCommand.NotifyCanExecuteChanged();

    internal bool Measured { get; }

    /// <summary>The root of the tree; empty when there is none.</summary>
    public IReadOnlyList<PlanNodeViewModel> Roots { get; }

    /// <summary>Whether the plan was read as a tree.</summary>
    public bool HasTree => Roots.Count > 0;

    /// <summary>The answer of the server, unchanged.</summary>
    public string Raw { get; }

    /// <summary>Where the plan came from, or why there is no tree.</summary>
    public string Note { get; }

    /// <summary>Whether the original answer shows instead of the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTree))]
    private bool _showRaw;

    /// <summary>Whether the boxes show instead of the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTree))]
    private bool _showGraph;

    /// <summary>Whether the comparison shows instead of the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTree))]
    private bool _showComparison;

    /// <summary>Whether the tree shows.</summary>
    public bool ShowTree => !ShowRaw && !ShowGraph && !ShowComparison;

    /// <summary>The differences from the kept plan, once compared.</summary>
    [ObservableProperty]
    private IReadOnlyList<PlanDifference> _differences = [];

    /// <summary>A message after keeping the plan.</summary>
    [ObservableProperty]
    private string? _keptNote;

    // One view at a time; switching one off goes back to the tree.
    partial void OnShowRawChanged(bool value)
    {
        if (value)
        {
            ShowGraph = ShowComparison = false;
        }
    }

    partial void OnShowGraphChanged(bool value)
    {
        if (value)
        {
            ShowRaw = ShowComparison = false;
        }
    }

    partial void OnShowComparisonChanged(bool value)
    {
        if (value)
        {
            ShowRaw = ShowGraph = false;
        }
    }

    private bool CanKeep() => HasTree;

    private bool CanCompare() => HasTree && _shelf.Kept is { } kept && !ReferenceEquals(kept, Roots[0].Node);

    [RelayCommand(CanExecute = nameof(CanKeep))]
    private void Keep()
    {
        _shelf.Keep(Roots[0].Node);
        KeptNote = Strings.PlanKept;
    }

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private void Compare()
    {
        Differences = PlanComparer.Compare(_shelf.Kept!, Roots[0].Node);
        ShowComparison = true;
    }

    /// <summary>The selected step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDetails))]
    private PlanNodeViewModel? _selected;

    /// <summary>Everything known about the selected step, one line per value.</summary>
    public string SelectedDetails => Selected is not { } step
        ? string.Empty
        : string.Join('\n', new[] { step.Title, step.Summary }.Where(t => t.Length > 0)
            .Concat(step.Node.Details.Select(d => d.Name + ": " + d.Value)));

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label of the switch to the original answer.</summary>
    public string OriginalText => Strings.PlanOriginal;

    /// <summary>Label of the copy button.</summary>
    public string CopyText => Strings.PlanCopy;

    /// <summary>Label of the switch to the boxes.</summary>
    public string GraphText => Strings.PlanGraph;

    /// <summary>Label of the keep button.</summary>
    public string KeepText => Strings.PlanKeep;

    /// <summary>Label of the compare button.</summary>
    public string CompareText => Strings.PlanCompare;

    /// <summary>How to read the comparison.</summary>
    public string CompareHelpText => Strings.PlanCompareHelp;

    /// <summary>Label of the measure button.</summary>
    public string MeasureText => Strings.MeasureButton;

    /// <summary>Label of the confirm button.</summary>
    public string ConfirmText => Strings.MeasureConfirm;

    /// <summary>Label of the refuse button.</summary>
    public string DismissText => Strings.MeasureDismiss;

    /// <summary>Label of the progress.</summary>
    public string RunningText => Strings.MeasureRunning;

    /// <summary>Label of the cancel button.</summary>
    public string StopText => Strings.MeasureStop;

    /// <summary>Accessible name of the tree.</summary>
    public string TreeName => Strings.QueriesPlan;

    /// <summary>Accessible name of the details.</summary>
    public string DetailsName => Strings.PlanDetails;
#pragma warning restore CA1822

    // The cost of a step includes what is below it, so what it costs by itself is the difference.
    private void MarkCostliest()
    {
        PlanNodeViewModel? worst = null;
        var most = 0d;
        var pending = new Stack<PlanNodeViewModel>(Roots);
        while (pending.TryPop(out var step))
        {
            var own = (step.Node.Cost ?? 0) - step.Node.Children.Sum(c => c.Cost ?? 0);
            if (own > most)
            {
                (worst, most) = (step, own);
            }

            foreach (var child in step.Children)
            {
                pending.Push(child);
            }
        }

        if (worst is not null)
        {
            worst.IsCostliest = true;
        }
    }
}
