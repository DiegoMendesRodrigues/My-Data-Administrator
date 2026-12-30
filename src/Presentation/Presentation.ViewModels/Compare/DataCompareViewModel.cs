using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Transfer;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Compare;

/// <summary>A source column and the target column it is compared with.</summary>
public sealed partial class CompareColumnRow : ViewModelBase
{
    internal CompareColumnRow(string source, IReadOnlyList<string> targets, ComparedColumn? paired)
    {
        Source = source;
        Choices = [Strings.DataCompareIgnore, .. targets];
        IsKey = paired?.IsKey == true;
        IsNotComparable = paired is { IsComparable: false };
        _target = paired is null ? Strings.DataCompareIgnore : paired.Target;
    }

    /// <summary>Column of the source.</summary>
    public string Source { get; }

    /// <summary>The target columns, and "ignore".</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>Whether it identifies the row; a key column cannot be ignored.</summary>
    public bool IsKey { get; }

    /// <summary>Whether the pair can be changed.</summary>
    public bool CanChange => !IsKey;

    /// <summary>Whether the types have no safe equivalence.</summary>
    public bool IsNotComparable { get; }

    /// <summary>Label of a key column.</summary>
    public string KeyText => Strings.DataCompareKey;

    /// <summary>Label of a column that cannot be compared.</summary>
    public string NotComparableText => Strings.DataCompareNotComparable;

    /// <summary>Accessible name of the choice.</summary>
    public string ChoiceName => Strings.Format(Strings.DataCompareColumnName, Source);

    [ObservableProperty]
    private string _target;

    internal TransferColumnMapping? Mapping => Target == Strings.DataCompareIgnore ? null : new TransferColumnMapping(Source, Target);
}

/// <summary>Columns that may identify the rows.</summary>
/// <param name="Columns">Target column names.</param>
public sealed record CompareKeyChoice(IReadOnlyList<string> Columns)
{
    /// <summary>The names, as shown.</summary>
    public string Label => string.Join(", ", Columns);
}

/// <summary>One cell of a difference.</summary>
/// <param name="Text">Column and value, or both values when they differ.</param>
/// <param name="IsChanged">Whether the two sides differ.</param>
public sealed record DifferenceCell(string Text, bool IsChanged);

/// <summary>One difference shown.</summary>
public sealed class DifferenceLine(DataDifferenceKind kind, IReadOnlyList<DifferenceCell> cells) : ViewModelBase
{
    /// <summary>Kind, in words.</summary>
    public string KindText { get; } = kind switch
    {
        DataDifferenceKind.Different => Strings.DataCompareKindDifferent,
        DataDifferenceKind.OnlySource => Strings.DataCompareKindOnlySource,
        _ => Strings.DataCompareKindOnlyTarget,
    };

    /// <summary>Whether the row differs.</summary>
    public bool IsDifferent => kind == DataDifferenceKind.Different;

    /// <summary>Whether the row is only in the source.</summary>
    public bool IsOnlySource => kind == DataDifferenceKind.OnlySource;

    /// <summary>Whether the row is only in the target.</summary>
    public bool IsOnlyTarget => kind == DataDifferenceKind.OnlyTarget;

    /// <summary>The cells.</summary>
    public IReadOnlyList<DifferenceCell> Cells { get; } = cells;
}

/// <summary>
/// The "Data" tab of the Compare page (RF-MDA-045, ADR-MDA-076): compares the rows of a table of the source with one of the
/// target, shows what differs and, after a confirmation, takes it to the target, in one direction only.
/// </summary>
public sealed partial class DataCompareViewModel : ViewModelBase
{
    private const int PageSize = 100;

    private readonly CompareViewModel _page;
    private readonly IUseCaseRunner _useCases;
    private readonly IScriptFileService? _files;
    private DataComparisonDto? _comparison;
    private List<DataDifference> _shown = [];
    private int _offset;
    private SyncDataRequest? _asked;
    private bool _showingKeys;
    private (CompareSource? Source, CompareSource? Target) _loadedFor;

    internal DataCompareViewModel(CompareViewModel page, IUseCaseRunner useCases, IScriptFileService? files)
    {
        _page = page;
        _useCases = useCases;
        _files = files;
        Operation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OperationViewModel.IsRunning))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        };
    }

    /// <summary>The comparison or synchronization that is running.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Whether something is running.</summary>
    public bool IsBusy => Operation.IsRunning;

    /// <summary>Whether the fields may change.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The reading of tables or columns in flight.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Tables of the source.</summary>
    public ObservableCollection<TransferTableItem> SourceTables { get; } = [];

    /// <summary>Tables of the target.</summary>
    public ObservableCollection<TransferTableItem> TargetTables { get; } = [];

    /// <summary>Columns of the source and what they are compared with.</summary>
    public ObservableCollection<CompareColumnRow> Columns { get; } = [];

    /// <summary>Keys the two tables declare; a choice only when there is more than one.</summary>
    public ObservableCollection<CompareKeyChoice> Keys { get; } = [];

    /// <summary>The key that identifies the rows.</summary>
    [ObservableProperty]
    private CompareKeyChoice? _selectedKey;

    /// <summary>Whether there is more than one key to choose from.</summary>
    public bool HasKeyChoice => Keys.Count > 1;

    /// <summary>Label of the key.</summary>
    public string KeyChoiceText => Strings.DataCompareKeyChoice;

    /// <summary>The differences of the page shown.</summary>
    public ObservableCollection<DifferenceLine> Differences { get; } = [];

    /// <summary>The table read.</summary>
    [ObservableProperty]
    private TransferTableItem? _sourceTable;

    /// <summary>The table written by a synchronization.</summary>
    [ObservableProperty]
    private TransferTableItem? _targetTable;

    /// <summary>Ignores spaces at the end.</summary>
    [ObservableProperty]
    private bool _trimTrailingSpaces;

    /// <summary>Empty text equals NULL.</summary>
    [ObservableProperty]
    private bool _emptyIsNull;

    /// <summary>Index into <see cref="Precisions"/>.</summary>
    [ObservableProperty]
    private int _precisionIndex = (int)DatePrecision.Microseconds;

    /// <summary>Decimal places of numbers; empty is exact.</summary>
    [ObservableProperty]
    private string _decimals = string.Empty;

    /// <summary>Whether rows only in the source are inserted.</summary>
    [ObservableProperty]
    private bool _insert = true;

    /// <summary>Whether different rows are updated.</summary>
    [ObservableProperty]
    private bool _update = true;

    /// <summary>Whether rows only in the target are deleted; off unless asked.</summary>
    [ObservableProperty]
    private bool _delete;

    /// <summary>What the synchronization waits for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation))]
    private IReadOnlyList<string> _confirmLines = [];

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether the columns show; a result folds them.</summary>
    [ObservableProperty]
    private bool _columnsExpanded = true;

    /// <summary>Whether a message shows.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether a confirmation waits.</summary>
    public bool HasPendingConfirmation => ConfirmLines.Count > 0;

    /// <summary>Date precisions, in the order of the enum.</summary>
    public IReadOnlyList<string> Precisions { get; } =
    [
        Strings.DataComparePrecisionDays, Strings.DataComparePrecisionSeconds,
        Strings.DataComparePrecisionMilliseconds, Strings.DataComparePrecisionMicroseconds,
    ];

    /// <summary>Whether there is a result.</summary>
    public bool HasResult => _comparison is not null;

    /// <summary>Count of equal rows.</summary>
    public string SameText => Count(Strings.DataCompareSame, _comparison?.Same);

    /// <summary>Count of different rows.</summary>
    public string DifferentText => Count(Strings.DataCompareDifferent, _comparison?.Different);

    /// <summary>Count of rows only in the source.</summary>
    public string OnlySourceText => Count(Strings.DataCompareOnlySource, _comparison?.OnlySource);

    /// <summary>Count of rows only in the target.</summary>
    public string OnlyTargetText => Count(Strings.DataCompareOnlyTarget, _comparison?.OnlyTarget);

    /// <summary>What the user should know about the result.</summary>
    public string Notes => _comparison is not { } found
        ? string.Empty
        : string.Join(" ", new[]
        {
            found.Snapshot ? null : Strings.DataCompareNoSnapshot,
            found.Columns.Any(c => !c.IsComparable)
                ? Strings.Format(Strings.DataCompareSkipped, string.Join(", ", found.Columns.Where(c => !c.IsComparable).Select(c => c.Source)))
                : null,
        }.Where(n => n is not null));

    /// <summary>Which differences show.</summary>
    public string ShownText => _shown.Count == 0
        ? string.Empty
        : Strings.Format(Strings.DataCompareShown, _offset + 1, Math.Min(_offset + PageSize, _shown.Count),
            _comparison!.Different + _comparison.OnlySource + _comparison.OnlyTarget);

    /// <summary>Whether something differs.</summary>
    public bool HasDifferences => _shown.Count > 0;

    /// <summary>Label of the source table.</summary>
    public string SourceTableText => Strings.DataCompareSourceTable;

    /// <summary>Label of the target table.</summary>
    public string TargetTableText => Strings.DataCompareTargetTable;

    /// <summary>Compare button.</summary>
    public string CompareText => Strings.DataCompareRun;

    /// <summary>Title of the columns.</summary>
    public string ColumnsText => Strings.DataCompareColumns;

    /// <summary>Option.</summary>
    public string TrimText => Strings.DataCompareTrim;

    /// <summary>Option.</summary>
    public string EmptyIsNullText => Strings.DataCompareEmptyIsNull;

    /// <summary>Option.</summary>
    public string PrecisionText => Strings.DataComparePrecision;

    /// <summary>Option.</summary>
    public string DecimalsText => Strings.DataCompareDecimals;

    /// <summary>What rounding does.</summary>
    public string DecimalsNote => Strings.DataCompareDecimalsNote;

    /// <summary>Title of the synchronization.</summary>
    public string SyncTitle => Strings.DataCompareSyncTitle;

    /// <summary>Option.</summary>
    public string InsertText => Strings.DataCompareInsert;

    /// <summary>Option.</summary>
    public string UpdateText => Strings.DataCompareUpdate;

    /// <summary>Option.</summary>
    public string DeleteText => Strings.DataCompareDelete;

    /// <summary>Synchronize button.</summary>
    public string SyncText => Strings.DataCompareSync;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.DataCompareConfirmButton;

    /// <summary>Cancel button.</summary>
    public string DismissText => Strings.CompareCancelButton;

    /// <summary>Previous page.</summary>
    public string PreviousText => Strings.DataComparePrevious;

    /// <summary>Next page.</summary>
    public string NextText => Strings.DataCompareNext;

    /// <summary>Report button.</summary>
    public string ReportText => Strings.DataCompareReportSave;

    private static string Count(string format, long? value) => Strings.Format(format, value ?? 0);

    private bool Connected => _page.Desired is { IsConnection: true } && _page.Current is { IsConnection: true };

    /// <summary>Puts a table of an open session as the source.</summary>
    public async Task ShowAsync(SessionWorkspaceViewModel source, string? schema, string table)
    {
        var side = _page.Sources.FirstOrDefault(s => s.Workspace == source);
        if (side is null)
        {
            return;
        }

        _page.SelectedTab = 1;
        _page.Desired = side;
        _page.Current ??= side;
        Refresh();
        await Loading;
        SourceTable = SourceTables.FirstOrDefault(t => t.Table.Name == table && (schema is null || t.Table.Schema == schema))
            ?? SourceTables.FirstOrDefault(t => t.Table.Name == table);
        await Loading;
    }

    // Loads the tables when the tab shows and the sides are not the ones already loaded.
    internal void Refresh()
    {
        if (_loadedFor == (_page.Desired, _page.Current))
        {
            return;
        }

        Loading = LoadTablesAsync();
    }

    internal void SidesChanged()
    {
        Forget();
        if (_page.IsDataTab)
        {
            Refresh();
        }
    }

    private async Task LoadTablesAsync()
    {
        var (source, target) = _loadedFor = (_page.Desired, _page.Current);
        SourceTables.Clear();
        TargetTables.Clear();
        Columns.Clear();
        if (!Connected)
        {
            ShowStatus(Strings.DataCompareNeedSides, error: false);
            return;
        }

        ShowStatus(null, error: false);
        foreach (var (side, list) in new[] { (source!, SourceTables), (target!, TargetTables) })
        {
            if (await _page.OpenSidesAsync([side]) is { } closed)
            {
                ShowStatus(Messages.Translate(closed.Message), error: true);
                return;
            }

            var session = side.SessionId;
            var tables = await _useCases.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(uc => uc.ExecuteAsync(session, CancellationToken.None));
            if (_loadedFor != (source, target))
            {
                return;
            }

            if (tables.IsFailure)
            {
                ShowStatus(ErrorTexts.Describe(tables.Error!.Code, tables.Error.Message), error: true);
                return;
            }

            list.Clear();
            foreach (var table in tables.Value)
            {
                list.Add(new TransferTableItem(table));
            }
        }
    }

    partial void OnSourceTableChanged(TransferTableItem? value)
    {
        if (value is not null && TargetTable is null)
        {
            var same = TargetTables.Where(t => string.Equals(t.Table.Name, value.Table.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            var picked = same.FirstOrDefault(t => t.Table.Schema == value.Table.Schema) ?? same.FirstOrDefault();

            // The same table of the same database would be compared with itself.
            if (picked is not null && (_page.Desired != _page.Current || picked.Table.ObjectId != value.Table.ObjectId))
            {
                TargetTable = picked;
                return;
            }
        }

        TablesChanged();
    }

    partial void OnTargetTableChanged(TransferTableItem? value) => TablesChanged();

    partial void OnTrimTrailingSpacesChanged(bool value) => Forget();

    partial void OnEmptyIsNullChanged(bool value) => Forget();

    partial void OnPrecisionIndexChanged(int value) => Forget();

    partial void OnDecimalsChanged(string value) => Forget();

    partial void OnInsertChanged(bool value) => ForgetConfirmation();

    partial void OnUpdateChanged(bool value) => ForgetConfirmation();

    partial void OnDeleteChanged(bool value) => ForgetConfirmation();

    private void TablesChanged()
    {
        Forget();
        Columns.Clear();
        ShowKeys([]);
        ColumnsExpanded = true;
        CompareCommand.NotifyCanExecuteChanged();
        if (SourceTable is not null && TargetTable is not null && Connected)
        {
            Loading = LoadColumnsAsync();
        }
    }

    private void ShowKeys(IReadOnlyList<IReadOnlyList<string>> choices)
    {
        _showingKeys = true;
        Keys.Clear();
        foreach (var choice in choices)
        {
            Keys.Add(new CompareKeyChoice(choice));
        }

        SelectedKey = Keys.FirstOrDefault();
        _showingKeys = false;
        OnPropertyChanged(nameof(HasKeyChoice));
    }

    partial void OnSelectedKeyChanged(CompareKeyChoice? value)
    {
        // Another key changes which columns are fixed, and the result of the old one says nothing any more.
        if (!_showingKeys && value is not null)
        {
            Forget();
            Loading = LoadColumnsAsync(value);
        }
    }

    private DataCompareRequest? Request(IReadOnlyList<TransferColumnMapping>? mapping, DataCompareOptions? options = null) =>
        _page.Desired is { } source && _page.Current is { } target && SourceTable is { } from && TargetTable is { } to
            ? new DataCompareRequest(source.SessionId, from.Table.ObjectId, target.SessionId, to.Table.ObjectId, mapping, options, SelectedKey?.Columns)
            : null;

    private async Task LoadColumnsAsync(CompareKeyChoice? key = null)
    {
        if (Request(null) is not { } built)
        {
            return;
        }

        var request = built with { KeyColumns = key?.Columns };

        var described = await _useCases.RunAsync<ICompareTableDataUseCase, Result<DataCompareColumnsDto>>(uc => uc.DescribeAsync(request, CancellationToken.None));
        if (SourceTable?.Table.ObjectId != request.SourceObjectId || TargetTable?.Table.ObjectId != request.TargetObjectId)
        {
            return;
        }

        Columns.Clear();
        if (described.IsFailure)
        {
            ShowStatus(ErrorTexts.Describe(described.Error!.Code, described.Error.Message), error: true);
        }
        else
        {
            if (key is null)
            {
                ShowKeys(described.Value.KeyChoices);
            }

            foreach (var column in described.Value.SourceColumns)
            {
                Columns.Add(new CompareColumnRow(column, described.Value.TargetColumns, described.Value.Columns.FirstOrDefault(c => c.Source == column)));
            }

            ShowStatus(described.Value.Problem is null ? null : ErrorTexts.Describe("compare.no_key", described.Value.Problem), described.Value.Problem is not null);
        }

        CompareCommand.NotifyCanExecuteChanged();
    }

    private void Forget()
    {
        _comparison = null;
        _shown = [];
        _offset = 0;
        Differences.Clear();
        ForgetConfirmation();
        ResultChanged();
    }

    private void ForgetConfirmation()
    {
        _asked = null;
        ConfirmLines = [];
        NotifyCommands();
    }

    private void ResultChanged()
    {
        foreach (var name in new[]
        {
            nameof(HasResult), nameof(SameText), nameof(DifferentText), nameof(OnlySourceText), nameof(OnlyTargetText), nameof(Notes),
            nameof(ShownText), nameof(HasDifferences),
        })
        {
            OnPropertyChanged(name);
        }

        NotifyCommands();
    }

    private void NotifyCommands()
    {
        CompareCommand.NotifyCanExecuteChanged();
        SyncCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        DismissCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        SaveReportCommand.NotifyCanExecuteChanged();
    }

    private bool CanCompare() => !IsBusy && Columns.Count > 0 && Columns.Any(c => c.IsKey);

    /// <summary>Compares the rows.</summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private async Task CompareAsync()
    {
        int? places = null;
        if (!string.IsNullOrWhiteSpace(Decimals))
        {
            if (!int.TryParse(Decimals, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed > 28)
            {
                ShowStatus(Strings.DataCompareDecimalsInvalid, error: true);
                return;
            }

            places = parsed;
        }

        var options = new DataCompareOptions(TrimTrailingSpaces, EmptyIsNull, (DatePrecision)Math.Clamp(PrecisionIndex, 0, 3), places);
        var mapping = Columns.Select(c => c.Mapping).Where(m => m is not null).Select(m => m!).ToList();
        if (await ReopenAsync() && Request(mapping, options) is { } request)
        {
            await RunCompareAsync(request, lead: null);
        }
    }

    // A side whose session was closed is opened again before it is used.
    private async Task<bool> ReopenAsync()
    {
        if (_page.Desired is not { } source || _page.Current is not { } target)
        {
            return false;
        }

        if (await _page.OpenSidesAsync([source, target]) is { } closed)
        {
            ShowStatus(Messages.Translate(closed.Message), error: true);
            return false;
        }

        return true;
    }

    private async Task RunCompareAsync(DataCompareRequest request, string? lead)
    {
        Forget();
        using var run = Operation.Begin(Strings.DataCompareStagePreparing);
        var progress = run.Progress(p => (
            p.Stage switch
            {
                "compare.source" => Strings.DataCompareStageSource,
                "compare.target" => Strings.DataCompareStageTarget,
                _ => Strings.DataCompareStageKeys,
            },
            Strings.Format(Strings.DataCompareRowsProgress, p.Completed ?? 0, p.Total ?? 0)));
        var token = run.Token;
        var result = await _useCases.RunAsync<ICompareTableDataUseCase, Result<DataComparisonDto>>(uc => uc.CompareAsync(request, progress, token));
        if (result.IsFailure)
        {
            ShowStatus(
                result.IsCancelled ? Strings.DataCompareCancelled : ErrorTexts.Describe(result.Error!.Code, result.Error.Message),
                error: !result.IsCancelled);
            return;
        }

        // The tables may have been changed while the servers answered.
        if (Request(request.Mapping) is not { } now || now.SourceObjectId != request.SourceObjectId || now.TargetObjectId != request.TargetObjectId)
        {
            return;
        }

        _comparison = result.Value;
        ColumnsExpanded = false;
        _shown = [.. _comparison.Differences.Take(DataCompareLimits.MaxShown)];
        var total = _comparison.Different + _comparison.OnlySource + _comparison.OnlyTarget;
        var message = total == 0 ? Strings.DataCompareDoneEqual : Strings.Format(Strings.DataCompareDone, total);
        ShowStatus(lead is null ? message : lead + " " + message, error: false);
        ResultChanged();
        await ShowPageAsync(0);
    }

    private async Task ShowPageAsync(int offset)
    {
        if (_comparison is not { } comparison)
        {
            return;
        }

        _offset = offset;
        var page = _shown.Skip(offset).Take(PageSize).ToList();
        Differences.Clear();
        if (page.Count > 0)
        {
            var rows = await _useCases.RunAsync<ICompareTableDataUseCase, Result<IReadOnlyList<DifferenceRowDto>>>(
                uc => uc.ReadRowsAsync(comparison, page, CancellationToken.None));
            if (!ReferenceEquals(comparison, _comparison) || offset != _offset)
            {
                return;
            }

            if (rows.IsFailure)
            {
                ShowStatus(ErrorTexts.Describe(rows.Error!.Code, rows.Error.Message), error: true);
                return;
            }

            var names = comparison.Columns.Where(c => c.IsComparable).Select(c => c.Source).ToList();
            foreach (var row in rows.Value)
            {
                Differences.Add(new DifferenceLine(row.Difference.Kind, [.. names.Select((name, i) => CellOf(name, i, row))]));
            }
        }

        ResultChanged();
    }

    private static DifferenceCell CellOf(string name, int index, DifferenceRowDto row)
    {
        string Value(IReadOnlyList<string?> values) => values[index] ?? Strings.DataCompareNull;
        var changed = row.Changed[index];
        return new DifferenceCell(
            changed ? $"≠ {name}: {Value(row.Source!)} → {Value(row.Target!)}" : $"{name}: {Value(row.Source ?? row.Target!)}",
            changed);
    }

    private bool CanPrevious() => !IsBusy && _offset > 0;

    private bool CanNext() => !IsBusy && _offset + PageSize < _shown.Count;

    /// <summary>Previous differences.</summary>
    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private Task PreviousAsync() => ShowPageAsync(Math.Max(0, _offset - PageSize));

    /// <summary>Next differences.</summary>
    [RelayCommand(CanExecute = nameof(CanNext))]
    private Task NextAsync() => ShowPageAsync(_offset + PageSize);

    private bool CanSync() => !IsBusy && !HasPendingConfirmation && _comparison is { } c
        && ((Insert && c.OnlySource > 0) || (Update && c.Different > 0) || (Delete && c.OnlyTarget > 0));

    /// <summary>Asks for the confirmation of the synchronization.</summary>
    [RelayCommand(CanExecute = nameof(CanSync))]
    private async Task SyncAsync()
    {
        if (_comparison is not { } comparison || !await ReopenAsync())
        {
            return;
        }

        // A comparison of sessions that are gone is made again before anything is confirmed.
        if (Request(comparison.Request.Mapping, comparison.Request.Options) is { } now
            && (now.SourceSessionId != comparison.Request.SourceSessionId || now.TargetSessionId != comparison.Request.TargetSessionId))
        {
            await RunCompareAsync(now, lead: null);
            return;
        }

        var request = new SyncDataRequest(comparison, Insert, Update, Delete);
        using var run = Operation.Begin(Strings.DataCompareStagePreparing);
        var token = run.Token;
        var asked = await _useCases.RunAsync<ISyncTableDataUseCase, Result<SyncDataResultDto>>(uc => uc.ExecuteAsync(request, null, token));
        if (asked.IsFailure)
        {
            ShowStatus(
                asked.IsCancelled ? Strings.DataCompareSyncCancelled : ErrorTexts.Describe(asked.Error!.Code, asked.Error.Message),
                error: !asked.IsCancelled);
            return;
        }

        if (!ReferenceEquals(comparison, _comparison) || asked.Value.Confirmation is not { } confirmation)
        {
            return;
        }

        var result = asked.Value;
        var lines = new List<string>
        {
            Strings.Format(Strings.DataCompareConfirm, TargetTable?.Label ?? confirmation.Target, result.Inserts, result.Updates, result.Deletes),
        };
        if (confirmation.Production)
        {
            lines.Add(Strings.DataCompareConfirmProduction);
        }

        if (result.ReferencingKeys.Count > 0 && result.Deletes + result.Updates > 0)
        {
            lines.Add(Strings.Format(Strings.DataCompareConfirmCascade, string.Join("; ", result.ReferencingKeys)));
        }

        if (result.Deletes > 0)
        {
            lines.Add(Strings.DataCompareConfirmTriggers);
        }

        _asked = request with { ConfirmationToken = confirmation.Token };
        ConfirmLines = lines;
        ShowStatus(null, error: false);
        NotifyCommands();
    }

    private bool CanAnswer() => !IsBusy && HasPendingConfirmation;

    /// <summary>Gives the synchronization up.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private void Dismiss()
    {
        ForgetConfirmation();
        ShowStatus(Strings.DataCompareSyncDismissed, error: false);
    }

    /// <summary>Runs the synchronization confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private async Task ConfirmAsync()
    {
        if (_asked is not { } request)
        {
            return;
        }

        ForgetConfirmation();
        SyncDataResultDto done;
        using (var run = Operation.Begin(Strings.DataCompareStageSync))
        {
            var progress = run.Progress(p => (
                Strings.DataCompareStageSync, Strings.Format(Strings.DataCompareChangesProgress, p.Completed ?? 0, p.Total ?? 0)));
            var token = run.Token;
            var result = await _useCases.RunAsync<ISyncTableDataUseCase, Result<SyncDataResultDto>>(uc => uc.ExecuteAsync(request, progress, token));
            if (result.IsFailure)
            {
                ShowStatus(
                    result.IsCancelled ? Strings.DataCompareSyncCancelled : ErrorTexts.Describe(result.Error!.Code, result.Error.Message),
                    error: !result.IsCancelled);
                return;
            }

            done = result.Value;
        }

        switch (done.Status)
        {
            case SyncDataStatus.Applied:
                var message = Strings.Format(Strings.DataCompareSyncDone, done.Inserts, done.Updates, done.Deletes);
                UserNotices.Post(false, message);

                // What the screen shows is compared again, so that it is never the state of before.
                await RunCompareAsync(request.Comparison.Request, message);
                break;
            case SyncDataStatus.Conflict:
                Forget();
                ShowStatus(Strings.Format(Strings.DataCompareSyncConflict, Messages.Translate(done.Message) ?? string.Empty), error: true);
                break;
            case SyncDataStatus.CommitUnknown:
                Forget();
                ShowStatus(Strings.DataCompareSyncUnknown, error: true);
                break;
            default:
                ShowStatus(Strings.Format(Strings.DataCompareSyncFailed, Messages.Translate(done.Message) ?? string.Empty), error: true);
                break;
        }
    }

    private bool CanSave() => !IsBusy && _comparison is not null;

    /// <summary>Saves the counts and the keys that differ as txt, csv or xlsx.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveReportAsync(string extension)
    {
        if (_comparison is not { } found || _files is null
            || await _files.PickReportFileAsync("data-comparison", extension, CancellationToken.None) is not { } path)
        {
            return;
        }

        var rows = found.Differences.Select(d => (IReadOnlyList<string>)
        [
            new DifferenceLine(d.Kind, []).KindText,
            string.Join(", ", (d.SourceKey ?? d.TargetKey ?? []).Select(k => Convert.ToString(k, CultureInfo.InvariantCulture))),
        ]).ToList();
        var request = new OperationReportRequest(
            path,
            Enum.Parse<OperationReportFormat>(extension, ignoreCase: true),
            [$"{SourceTable?.Label} → {TargetTable?.Label}", SameText, DifferentText, OnlySourceText, OnlyTargetText],
            [Strings.DataCompareReportKind, Strings.DataCompareReportKey],
            rows);
        var saved = await _useCases.RunAsync<IOperationReportUseCase, Result<Unit>>(uc => uc.SaveAsync(request, CancellationToken.None));
        if (saved.IsFailure)
        {
            ShowStatus(Strings.Format(Strings.ImportReportFailed, Messages.Translate(saved.Error!.Message)), error: true);
        }
        else
        {
            ShowStatus(Strings.Format(Strings.ImportReportSaved, path), error: false);
            UserNotices.Post(false, Status);
        }
    }

    private void ShowStatus(string? message, bool error)
    {
        Status = message;
        StatusIsError = error;
        if (error && message is not null)
        {
            UserNotices.Post(true, message);
        }
    }
}
