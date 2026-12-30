using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A column of a table of the batch, as the user sets it.</summary>
public sealed partial class GenerationColumnItem : ViewModelBase
{
    internal GenerationColumnItem(GenerationColumnPlan plan)
    {
        Plan = plan;
        Generators = [.. plan.Generators.Select(g => new ChoiceItem(g, Strings.GenerationText("gen_" + g)))];
        _selected = Generators.FirstOrDefault(g => g.Value == plan.Generator);
        _nullPercent = plan.NullPercent.ToString(CultureInfo.InvariantCulture);
        _argument = plan.Argument ?? string.Empty;
    }

    internal GenerationColumnPlan Plan { get; }

    internal bool Touched { get; private set; }

    /// <summary>Column name.</summary>
    public string Name => Plan.Name;

    /// <summary>Native type.</summary>
    public string Type => Plan.Type;

    /// <summary>Generators that fit.</summary>
    public IReadOnlyList<ChoiceItem> Generators { get; }

    /// <summary>Whether a generator can be chosen.</summary>
    public bool HasGenerators => Generators.Count > 0;

    /// <summary>Who fills the column when it is not a generator.</summary>
    public string FilledByText => Plan.IsIdentity ? Strings.GenerationText("identity")
        : Plan.ReferencedTable is { } table ? Strings.Format(Strings.GenerationText("fromTable"), table)
        : Generators.Count == 0 ? Strings.GenerationText("noGenerator") : string.Empty;

    /// <summary>Whether NULL can be chosen.</summary>
    public bool CanBeNull => Plan.Nullable && !Plan.IsIdentity;

    /// <summary>Whether the list of values applies.</summary>
    public bool IsList => Selected?.Value == GeneratorIds.List;

    /// <summary>Accessible name of the generator box.</summary>
    public string GeneratorName => Strings.Format(Strings.GenerationText("generatorOf"), Name);

    /// <summary>Accessible name of the null box.</summary>
    public string NullName => Strings.Format(Strings.GenerationText("nullOf"), Name);

    /// <summary>Accessible name of the list box.</summary>
    public string ListName => Strings.Format(Strings.GenerationText("listOf"), Name);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsList))]
    private ChoiceItem? _selected;

    /// <summary>Share of NULL, as typed.</summary>
    [ObservableProperty]
    private string _nullPercent;

    /// <summary>Values of the list, separated by semicolons.</summary>
    [ObservableProperty]
    private string _argument;

    partial void OnSelectedChanged(ChoiceItem? value) => Touched = true;

    partial void OnNullPercentChanged(string value) => Touched = true;

    partial void OnArgumentChanged(string value) => Touched = true;

    internal GenerationColumnChoice Choice() => new(
        Name,
        Selected?.Value,
        int.TryParse(NullPercent, NumberStyles.None, CultureInfo.InvariantCulture, out var percent) ? Math.Clamp(percent, 0, 100) : 0,
        Argument.Length == 0 ? null : Argument);
}

/// <summary>A table of the batch.</summary>
public sealed partial class GenerationTableItem : ViewModelBase
{
    private readonly Action<GenerationTableItem> _remove;

    internal GenerationTableItem(GenerationTablePlan plan, Action<GenerationTableItem> remove)
    {
        Plan = plan;
        _remove = remove;
        _rows = plan.Rows.ToString(CultureInfo.InvariantCulture);
        Columns = [.. plan.Columns.Select(c => new GenerationColumnItem(c))];
    }

    internal GenerationTablePlan Plan { get; }

    internal bool RowsTouched { get; private set; }

    /// <summary><c>schema.name</c>.</summary>
    public string Key => Plan.Key;

    /// <summary>Columns.</summary>
    public IReadOnlyList<GenerationColumnItem> Columns { get; }

    /// <summary>Rows wanted, as typed.</summary>
    [ObservableProperty]
    private string _rows;

    partial void OnRowsChanged(string value) => RowsTouched = true;

    /// <summary>Whether the user picked it.</summary>
    public string OriginText => Plan.Blocked?.Code == "blocked.excluded" ? Strings.GenerationText("excluded")
        : Plan.Chosen ? Strings.GenerationText("chosen")
        : Strings.Format(Strings.GenerationText("includedBy"), Plan.IncludedBy ?? string.Empty);

    /// <summary>Whether the table is written.</summary>
    public bool IsLive => Plan.Blocked is null;

    /// <summary>Why it is not.</summary>
    public string BlockedText => Plan.Blocked is { } note ? Strings.Format(Strings.GenerationText(note.Code), note.Detail ?? string.Empty) : string.Empty;

    /// <summary>Warnings.</summary>
    public IReadOnlyList<string> Notes => [.. Plan.Notes.Select(n => Strings.Format(Strings.GenerationText(n.Code), n.Detail ?? string.Empty))];

    /// <summary>Accessible name of the quantity box.</summary>
    public string RowsName => Strings.Format(Strings.GenerationText("rowsOf"), Key);

    /// <summary>Text of the button that takes the table out, or back.</summary>
    public string RemoveText => Plan.Blocked?.Code == "blocked.excluded" ? Strings.GenerationText("include") : Strings.GenerationText("remove");

    /// <summary>Takes the table out of the batch, or back into it.</summary>
    [RelayCommand]
    private void Remove() => _remove(this);
}

/// <summary>One table of the report.</summary>
public sealed record GenerationResultLine(string Text, bool IsSuccess)
{
    /// <summary>Whether it did not go.</summary>
    public bool IsFailure => !IsSuccess;
}

/// <summary>
/// The window that writes fictitious rows in tables of an open session (RF-MDA-036, ADR-MDA-077): tables and quantities,
/// generators, preview, confirmation and report. Nothing is written before the confirmation.
/// </summary>
public sealed partial class GenerateDataViewModel : ViewModelBase
{
    private const int TablesStep = 0;
    private const int ColumnsStep = 1;
    private const int PreviewStep = 2;
    private const int ConfirmStep = 3;
    private const int ReportStep = 4;

    private readonly SessionWorkspaceViewModel _owner;
    private readonly Dictionary<string, GenerationTableChoice> _choices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, GenerationColumnChoice>> _columns = new(StringComparer.Ordinal);
    private readonly string? _initialSchema;
    private readonly string? _initialTable;
    private GenerationRequest? _asked;
    private GenerationReportDto? _report;
    private OperationViewModel.Run? _run;

    internal GenerateDataViewModel(SessionWorkspaceViewModel owner, string? schema, string? table)
    {
        _owner = owner;
        _initialSchema = schema;
        _initialTable = table;
        Operation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OperationViewModel.IsRunning))
            {
                Refresh();
            }
        };
    }

    /// <summary>Title of the window.</summary>
    public string Title => Strings.Format(Strings.GenerationText("title"), _owner.Title);

    /// <summary>Progress of the running operation.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Tables of the batch.</summary>
    public ObservableCollection<GenerationTableItem> Tables { get; } = [];

    /// <summary>Tables that can be added.</summary>
    public ObservableCollection<ChoiceItem> AvailableTables { get; } = [];

    /// <summary>Rows of the preview, per table.</summary>
    public ObservableCollection<GenerationPreviewTable> Previews { get; } = [];

    /// <summary>Result of each table.</summary>
    public ObservableCollection<GenerationResultLine> Results { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTables), nameof(IsColumns), nameof(IsPreview), nameof(IsConfirm), nameof(IsReport), nameof(StepTitle))]
    private int _step;

    /// <summary>Seed, as typed.</summary>
    [ObservableProperty]
    private string _seed = "1";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTableCommand))]
    private ChoiceItem? _tableToAdd;

    /// <summary>Table whose columns show.</summary>
    [ObservableProperty]
    private GenerationTableItem? _selectedTable;

    /// <summary>Table whose preview shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepTitle))]
    private GenerationPreviewTable? _selectedPreview;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether the message is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>What the confirmation says.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation))]
    private IReadOnlyList<string>? _confirmLines;

    /// <summary>Whether a confirmation waits for an answer.</summary>
    public bool HasPendingConfirmation => ConfirmLines is not null;

    /// <summary>Whether a ready solution can be tried.</summary>
    public bool HasSuggestions => _report?.Results.Any(r => r.Suggestions is { Count: > 0 }) == true;

    /// <summary>Whether the first step shows.</summary>
    public bool IsTables => Step == TablesStep;

    /// <summary>Whether the generators show.</summary>
    public bool IsColumns => Step == ColumnsStep;

    /// <summary>Whether the preview shows.</summary>
    public bool IsPreview => Step == PreviewStep;

    /// <summary>Whether the confirmation shows.</summary>
    public bool IsConfirm => Step == ConfirmStep;

    /// <summary>Whether the report shows.</summary>
    public bool IsReport => Step == ReportStep;

    /// <summary>Name of the step.</summary>
    public string StepTitle => Step == PreviewStep
        ? Strings.Format(
            Strings.GenerationText(SelectedPreview?.Rows.Count == 1 ? "stepPreviewOne" : "stepPreview"), SelectedPreview?.Rows.Count ?? 0)
        : Strings.GenerationText("step" + Step.ToString(CultureInfo.InvariantCulture));

    /// <summary>Explains the fixed reference date.</summary>
    public string ReferenceText => Strings.Format(Strings.GenerationText("reference"), GenerationLimits.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>Loads the tables of the database and plans the first one.</summary>
    public async Task LoadAsync()
    {
        var session = _owner.Session.SessionId.Value;
        using (var run = Start(Strings.GenerationText("loading")))
        {
            // The structure names the tables as the plan does (no schema where the dialect has none).
            var read = await _owner.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(u => u.ExecuteAsync(session, null, run.Token));
            if (read.IsFailure)
            {
                Show(read.Error, read.IsCancelled);
                return;
            }

            _schema = read.Value.Tables;
        }

        for (var i = 0; i < _schema.Count; i++)
        {
            var table = _schema[i];
            AvailableTables.Add(new ChoiceItem(i.ToString(CultureInfo.InvariantCulture), table.Schema is null ? table.Name : table.Schema + "." + table.Name));
        }

        if (_initialTable is not null)
        {
            var found = _schema.FirstOrDefault(t => t.Name == _initialTable && t.Schema == _initialSchema)
                ?? _schema.FirstOrDefault(t => t.Name == _initialTable);
            if (found is not null)
            {
                await AddAsync(found);
            }
        }
    }

    private IReadOnlyList<SchemaTable> _schema = [];

    /// <summary>Cancels what is running; the window is closing.</summary>
    public void Stop() => _run?.Cancel();

    private bool CanAdd() => TableToAdd is not null && !Operation.IsRunning;

    /// <summary>Adds the table of the list to the batch.</summary>
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddTableAsync()
    {
        if (TableToAdd is { } choice)
        {
            await AddAsync(_schema[int.Parse(choice.Value, CultureInfo.InvariantCulture)]);
        }
    }

    private async Task AddAsync(SchemaTable table)
    {
        Capture();
        var key = table.Schema is null ? table.Name : table.Schema + "." + table.Name;
        _choices[key] = new GenerationTableChoice(table.Schema, table.Name, true, _choices.GetValueOrDefault(key)?.Rows);
        await AnalyseAsync(Step);
    }

    private bool CanMove() => !Operation.IsRunning && Step < ConfirmStep;

    /// <summary>The next step, checked against the database.</summary>
    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task NextAsync()
    {
        Capture();
        switch (Step)
        {
            case TablesStep:
                await AnalyseAsync(ColumnsStep);
                break;
            case ColumnsStep:
                await AnalyseAsync(PreviewStep);
                break;
            case PreviewStep:
                await AskAsync();
                break;
        }
    }

    private bool CanBack() => !Operation.IsRunning && Step is ColumnsStep or PreviewStep or ConfirmStep;

    /// <summary>The previous step.</summary>
    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        ForgetConfirmation();
        Step--;
        Refresh();
    }

    private GenerationRequest? Request()
    {
        if (!int.TryParse(Seed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seed))
        {
            Show(Strings.GenerationText("seedInvalid"), error: true);
            return null;
        }

        if (!_choices.Values.Any(c => c.Chosen && !c.Excluded))
        {
            Show(Strings.GenerationText("noTables"), error: true);
            return null;
        }

        return new GenerationRequest(
            _owner.Session.SessionId.Value,
            [.. _choices.Select(c => c.Value with { Columns = _columns.TryGetValue(c.Key, out var columns) ? [.. columns.Values] : null })],
            seed);
    }

    // Keeps what the user changed on screen.
    private void Capture()
    {
        foreach (var table in Tables)
        {
            var key = table.Key;
            var choice = _choices.GetValueOrDefault(key) ?? new GenerationTableChoice(table.Plan.Schema, table.Plan.Name, Chosen: false);
            if (table.RowsTouched && int.TryParse(table.Rows, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) && rows > 0)
            {
                _choices[key] = choice with { Rows = rows };
            }

            foreach (var column in table.Columns.Where(c => c.Touched))
            {
                if (!_columns.TryGetValue(key, out var columns))
                {
                    _columns[key] = columns = new(StringComparer.Ordinal);
                }

                columns[column.Name] = column.Choice();
                if (!_choices.ContainsKey(key))
                {
                    _choices[key] = choice;
                }
            }
        }
    }

    private void Remove(GenerationTableItem item)
    {
        Capture();
        var key = item.Key;
        var choice = _choices.GetValueOrDefault(key) ?? new GenerationTableChoice(item.Plan.Schema, item.Plan.Name, Chosen: false);
        if (item.Plan.Blocked?.Code == "blocked.excluded")
        {
            _choices[key] = choice with { Excluded = false };
        }
        else if (choice.Chosen)
        {
            _choices.Remove(key);
        }
        else
        {
            _choices[key] = choice with { Excluded = true };
        }

        if (!_choices.Values.Any(c => c.Chosen && !c.Excluded))
        {
            Tables.Clear();
            Previews.Clear();
            SelectedTable = null;
            Step = TablesStep;
            return;
        }

        _ = AnalyseAsync(Step);
    }

    private async Task<bool> AnalyseAsync(int target)
    {
        ForgetConfirmation();
        if (Request() is not { } request)
        {
            return false;
        }

        GenerationPreviewDto preview;
        using (var run = Start(Strings.GenerationText("analyzing")))
        {
            var progress = run.Progress(p => (
                Strings.GenerationText("analyzing"), p.Total is > 0 ? Strings.Format(Strings.GenerationText("tablesAnalyzed"), p.Completed ?? 0, p.Total) : null));
            var token = run.Token;
            var result = await _owner.RunAsync<IPreviewGeneratedDataUseCase, Result<GenerationPreviewDto>>(
                u => u.ExecuteAsync(request, progress, token));
            if (result.IsFailure)
            {
                Show(result.Error, result.IsCancelled);
                return false;
            }

            preview = result.Value;
        }

        ShowPlan(preview.Plan);
        var shown = SelectedPreview?.Table;
        Previews.Clear();
        foreach (var table in preview.Previews)
        {
            Previews.Add(table);
        }

        SelectedPreview = Previews.FirstOrDefault(p => p.Table == shown) ?? Previews.FirstOrDefault();
        Step = target;
        Show(preview.Plan.TotalRows > GenerationLimits.LargeRows ? Strings.GenerationText("large") : null, error: false);
        Refresh();
        return true;
    }

    private void ShowPlan(GenerationPlan plan)
    {
        var selected = SelectedTable?.Key;
        Tables.Clear();
        foreach (var table in plan.Tables)
        {
            Tables.Add(new GenerationTableItem(table, Remove));
        }

        SelectedTable = Tables.FirstOrDefault(t => t.Key == selected) ?? Tables.FirstOrDefault();
    }

    private async Task AskAsync()
    {
        if (Request() is not { } request)
        {
            return;
        }

        GenerationReportDto report;
        using (var run = Start(Strings.GenerationText("analyzing")))
        {
            var token = run.Token;
            var result = await _owner.RunAsync<IGenerateDataUseCase, Result<GenerationReportDto>>(u => u.ExecuteAsync(request, null, token));
            if (result.IsFailure)
            {
                Show(result.Error, result.IsCancelled);
                return;
            }

            report = result.Value;
        }

        ShowPlan(report.Plan);
        if (report.Confirmation is not { } confirmation)
        {
            Show(Strings.GenerationText("nothing"), error: true);
            return;
        }

        var live = report.Plan.Tables.Where(t => t.Blocked is null).ToList();
        var lines = new List<string> { Strings.Format(Strings.GenerationText("confirm"), report.Plan.TotalRows, live.Count, _owner.Title) };
        lines.AddRange(live.Select(t => Strings.Format(
            t.Chosen ? Strings.GenerationText("confirmTable") : Strings.GenerationText("confirmIncluded"), t.Key, t.Rows, t.IncludedBy ?? string.Empty)));
        lines.AddRange(live.SelectMany(t => t.Notes.Where(n => n.Code == "fk.nulled")
            .Select(n => t.Key + ": " + Strings.Format(Strings.GenerationText(n.Code), n.Detail ?? string.Empty))));
        lines.AddRange(report.Plan.Tables.Where(t => t.Blocked is not null).Select(t => Strings.Format(Strings.GenerationText("confirmBlocked"), t.Key)));
        if (report.Production)
        {
            lines.Add(Strings.GenerationText("production"));
        }

        lines.Add(Strings.GenerationText(report.Transactional ? "transactional" : "notTransactional"));
        lines.Add(Strings.GenerationText("noUndo"));
        if (report.Plan.TotalRows > GenerationLimits.LargeRows)
        {
            lines.Add(Strings.GenerationText("large"));
        }

        _asked = request with { ConfirmationToken = confirmation.Token };
        ConfirmLines = lines;
        Step = ConfirmStep;
        Show(null, error: false);
        Refresh();
    }

    private bool CanAnswer() => !Operation.IsRunning && HasPendingConfirmation;

    /// <summary>Gives the writing up.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private void Dismiss()
    {
        ForgetConfirmation();
        Step = PreviewStep;
        Show(Strings.GenerationText("dismissed"), error: false);
        Refresh();
    }

    /// <summary>Writes the rows confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private async Task ConfirmAsync()
    {
        if (_asked is not { } request)
        {
            return;
        }

        ForgetConfirmation();
        GenerationReportDto report;
        using (var run = Start(Strings.GenerationText("writing")))
        {
            var progress = run.Progress(p => p.Stage switch
            {
                "write" or "analyze" or "completed" => (
                    Strings.GenerationText(p.Stage == "analyze" ? "analyzing" : "writing"),
                    p.Total is > 0 ? Strings.Format(Strings.GenerationText("rowsWritten"), p.Completed ?? 0, p.Total) : null),
                _ => (Strings.Format(Strings.GenerationText("writingTable"), p.Stage),
                    p.Total is > 0 ? Strings.Format(Strings.GenerationText("rowsWritten"), p.Completed ?? 0, p.Total) : null),
            });
            var token = run.Token;
            var result = await _owner.RunAsync<IGenerateDataUseCase, Result<GenerationReportDto>>(u => u.ExecuteAsync(request, progress, token));
            if (result.IsFailure)
            {
                Step = PreviewStep;
                Show(result.Error, result.IsCancelled);
                return;
            }

            report = result.Value;
        }

        if (report.Confirmation is not null)
        {
            // The plan changed, or the confirmation expired: nothing was written and the question is made again.
            await AskAsync();
            return;
        }

        _report = report;
        Results.Clear();
        foreach (var line in report.Results)
        {
            Results.Add(new GenerationResultLine(Describe(line, report.Transactional), line.Status == GenerationStatus.Completed));
        }

        Step = ReportStep;
        var summary = Strings.Format(
            Strings.GenerationText(report.Applied ? "done" : "partial"),
            report.Results.Sum(r => r.Rows), report.Results.Count(r => r.Status == GenerationStatus.Completed), report.Results.Count);
        Show(summary, !report.Applied);
        UserNotices.Post(!report.Applied, summary);
        OnPropertyChanged(nameof(HasSuggestions));
        Refresh();
    }

    private static string Describe(GenerationTableResult result, bool transactional)
    {
        var text = result.Status switch
        {
            GenerationStatus.Completed => Strings.Format(Strings.GenerationText("resultDone"), result.Table, result.Rows),
            GenerationStatus.NotStarted => Strings.Format(Strings.GenerationText("resultNotStarted"), result.Table),
            GenerationStatus.Unknown => Strings.Format(Strings.GenerationText("resultUnknown"), result.Table),
            _ => Strings.Format(Strings.GenerationText(transactional ? "resultFailed" : "resultFailedKept"), result.Table, result.Rows),
        };
        if (result.KeyRange is { } range)
        {
            text += " " + Strings.Format(Strings.GenerationText("keyRange"), range);
        }

        if (Messages.Translate(result.Message) is { } message)
        {
            text += " " + ErrorTexts.Describe(result.ErrorCode, message);
        }

        foreach (var suggestion in result.Suggestions ?? [])
        {
            text += " " + Strings.Format(Strings.GenerationText(
                suggestion.NullPercent is not null ? "suggestNull" : suggestion.Generator == GeneratorIds.Skip ? "suggestSkip" : "suggestSequence"), suggestion.Column);
        }

        return text;
    }

    /// <summary>Applies the ready solutions, leaves out what is done and asks again.</summary>
    [RelayCommand]
    private async Task ApplySuggestionsAsync()
    {
        if (_report is not { } report)
        {
            return;
        }

        foreach (var result in report.Results)
        {
            var plan = report.Plan.Tables.First(t => t.Key == result.Table);
            var choice = _choices.GetValueOrDefault(result.Table) ?? new GenerationTableChoice(plan.Schema, plan.Name, Chosen: false, plan.Rows);
            if (result.Status == GenerationStatus.Completed)
            {
                _choices.Remove(result.Table);
                continue;
            }

            _choices[result.Table] = choice with { Rows = plan.Rows };
            foreach (var suggestion in result.Suggestions ?? [])
            {
                if (!_columns.TryGetValue(result.Table, out var columns))
                {
                    _columns[result.Table] = columns = new(StringComparer.Ordinal);
                }

                var before = columns.GetValueOrDefault(suggestion.Column) ?? new GenerationColumnChoice(suggestion.Column);
                columns[suggestion.Column] = before with
                {
                    GeneratorId = suggestion.Generator ?? before.GeneratorId,
                    NullPercent = suggestion.NullPercent ?? before.NullPercent,
                };
            }
        }

        Tables.Clear();
        _report = null;
        Results.Clear();
        OnPropertyChanged(nameof(HasSuggestions));
        await AnalyseAsync(PreviewStep);
    }

    /// <summary>Saves the report as <c>txt</c>, <c>csv</c> or <c>xlsx</c>; values and server messages are left out.</summary>
    [RelayCommand]
    private async Task SaveReportAsync(string extension)
    {
        if (_report is not { } report
            || await _owner.Files.PickReportFileAsync("data-generation", extension, CancellationToken.None) is not { } path)
        {
            return;
        }

        var request = new OperationReportRequest(
            path,
            Enum.Parse<OperationReportFormat>(extension, ignoreCase: true),
            [Title, Status ?? string.Empty],
            [Strings.GenerationText("reportTable"), Strings.GenerationText("reportRows"), Strings.GenerationText("reportState"), Strings.GenerationText("reportCode")],
            [.. report.Results.Select(r => (IReadOnlyList<string>)
                [r.Table, r.Rows.ToString(CultureInfo.InvariantCulture), Strings.GenerationText("status" + r.Status), r.ErrorCode ?? string.Empty])]);
        var saved = await _owner.RunAsync<IOperationReportUseCase, Result<Unit>>(u => u.SaveAsync(request, CancellationToken.None));
        if (saved.IsFailure)
        {
            Show(Strings.Format(Strings.ImportReportFailed, Messages.Translate(saved.Error!.Message)), error: true);
        }
        else
        {
            Show(Strings.Format(Strings.ImportReportSaved, path), error: false);
            UserNotices.Post(false, Status);
        }
    }

    private OperationViewModel.Run Start(string stage)
    {
        _run = Operation.Begin(stage);
        return _run;
    }

    private void ForgetConfirmation()
    {
        _asked = null;
        ConfirmLines = null;
    }

    private void Show(string? text, bool error)
    {
        StatusIsError = error;
        Status = text;
    }

    private void Show(Error? error, bool cancelled)
    {
        Show(cancelled ? Strings.GenerationText("cancelled") : ErrorTexts.Describe(error?.Code, error?.Message), !cancelled);
        Refresh();
    }

    private void Refresh()
    {
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        AddTableCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        DismissCommand.NotifyCanExecuteChanged();
    }
}
