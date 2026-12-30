using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>An import that ran: what was asked and what happened.</summary>
public sealed record ImportResult(MyDataAdministrator.Application.Contracts.Import.ImportRequest Request, ImportReportDto Report);

/// <summary>A column of the table and the file column that fills it.</summary>
public sealed partial class ImportMappingRowViewModel : ViewModelBase
{
    internal ImportMappingRowViewModel(ImportTargetColumnDto target, IReadOnlyList<ChoiceItem> sources, ChoiceItem selected)
    {
        Name = target.Name;
        Mappable = target.Mappable;
        TypeText = !target.Mappable
            ? Strings.ImportNotMappable
            : target.IsPrimaryKey ? (target.DataType ?? string.Empty) + " · " + Strings.ImportPrimaryKey : target.DataType ?? string.Empty;
        Sources = sources;
        _selected = selected;
    }

    /// <summary>Column name in the table.</summary>
    public string Name { get; }

    /// <summary>Type and notes.</summary>
    public string TypeText { get; }

    /// <summary>Whether the import can fill it.</summary>
    public bool Mappable { get; }

    /// <summary>File columns to choose from, plus "do not import".</summary>
    public IReadOnlyList<ChoiceItem> Sources { get; }

    /// <summary>The chosen file column; an empty value means none.</summary>
    [ObservableProperty]
    private ChoiceItem _selected;
}

/// <summary>
/// Import of a file into the open table (RF-MDA-032, RN-MDA-009, ADR-MDA-019): choose the file, see the first rows,
/// map the columns, analyse (the impact summary and the confirmation), then apply in one transaction.
/// </summary>
public sealed partial class ImportViewModel : ViewModelBase
{
    private readonly SessionWorkspaceViewModel _owner;
    private readonly string _objectId;
    private readonly Func<Task> _reloadGrid;
    private ImportRequest? _awaiting;

    internal ImportViewModel(SessionWorkspaceViewModel owner, string objectId, Func<Task> reloadGrid)
    {
        _owner = owner;
        _objectId = objectId;
        _reloadGrid = reloadGrid;
    }

    /// <summary>Format chosen in the wizard; without it the extension of the file decides.</summary>
    internal ImportFormat? Format { get; init; }

    /// <summary>Column separator of a delimited file, when it is not the usual one of the format.</summary>
    internal char? Delimiter { get; init; }

    /// <summary>Path of the chosen file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile))]
    private string? _filePath;

    /// <summary>Whether the first row names the columns.</summary>
    [ObservableProperty]
    private bool _hasHeader = true;

    /// <summary>Whether the text file is Latin-1 instead of UTF-8.</summary>
    [ObservableProperty]
    private bool _latin1;

    /// <summary>Whether an empty field in a text column becomes NULL.</summary>
    [ObservableProperty]
    private bool _emptyTextIsNull;

    /// <summary>Sheets of an XLSX.</summary>
    public ObservableCollection<string> Sheets { get; } = [];

    /// <summary>The sheet to read.</summary>
    [ObservableProperty]
    private string? _selectedSheet;

    /// <summary>The first rows of the file, one line each.</summary>
    public ObservableCollection<string> PreviewLines { get; } = [];

    /// <summary>The mapping of every column of the table.</summary>
    public ObservableCollection<ImportMappingRowViewModel> Mapping { get; } = [];

    /// <summary>The impact summary, once analysed.</summary>
    [ObservableProperty]
    private string? _summary;

    /// <summary>Errors found by the analysis, one line per column and code (no values).</summary>
    public ObservableCollection<string> ErrorLines { get; } = [];

    /// <summary>The question shown before the file is applied.</summary>
    [ObservableProperty]
    private ConfirmationPromptViewModel? _confirmation;

    private const int MaxShownFailures = 200;

    /// <summary>The finished import, whose report can be saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private ImportResult? _result;

    /// <summary>Whether an import finished.</summary>
    public bool HasResult => Result is not null;

    /// <summary>Target, file and totals of the finished import.</summary>
    public ObservableCollection<string> ResultLines { get; } = [];

    /// <summary>Label.</summary>
    public string SaveReportText => Strings.ImportReportSave;

    /// <summary>Whether the import panel is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Whether an analysis or import is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Progress, result or failure.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a file was chosen.</summary>
    public bool HasFile => !string.IsNullOrEmpty(FilePath);

    /// <summary>Whether <see cref="Status"/> has text.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether the file is an XLSX with more than one sheet.</summary>
    public bool HasSheets => Sheets.Count > 1;

    /// <summary>Label.</summary>
    public string ImportText => Strings.ImportButton;

    /// <summary>Label.</summary>
    public string HeaderText => Strings.ImportHasHeader;

    /// <summary>Label.</summary>
    public string Latin1Text => Strings.ImportLatin1;

    /// <summary>Label.</summary>
    public string EmptyNullText => Strings.ImportEmptyNull;

    /// <summary>Label.</summary>
    public string SheetText => Strings.ImportSheet;

    /// <summary>Label.</summary>
    public string PreviewTitle => Strings.ImportPreviewTitle;

    /// <summary>Label.</summary>
    public string MappingTitle => Strings.ImportMappingTitle;

    /// <summary>Label.</summary>
    public string AnalyzeText => Strings.ImportAnalyze;

    /// <summary>Label.</summary>
    public string CancelText => Strings.ImportCancel;

    private bool CanAct() => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        ChooseCommand.NotifyCanExecuteChanged();
        AnalyzeCommand.NotifyCanExecuteChanged();
    }

    partial void OnHasHeaderChanged(bool value) => _ = ReloadPreviewAsync();

    partial void OnLatin1Changed(bool value) => _ = ReloadPreviewAsync();

    partial void OnSelectedSheetChanged(string? value) => _ = ReloadPreviewAsync();

    /// <summary>Opens the panel and asks for the file.</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task ChooseAsync(CancellationToken cancellationToken)
    {
        var path = await _owner.Files.PickImportFileAsync(cancellationToken);
        if (path is null)
        {
            return;
        }

        await LoadFileAsync(path, cancellationToken);
    }

    /// <summary>Reads the first rows of a file and suggests the mapping.</summary>
    internal async Task LoadFileAsync(string path, CancellationToken cancellationToken)
    {
        IsOpen = true;
        FilePath = path;
        Sheets.Clear();
        SelectedSheet = null;
        ResetAnalysis();
        await LoadPreviewAsync(cancellationToken);
    }

    /// <summary>Closes the panel.</summary>
    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        ResetAnalysis();
        Status = null;
    }

    internal static ImportFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" or ".txt" => ImportFormat.Csv,
        ".tsv" => ImportFormat.Tsv,
        ".json" => ImportFormat.Json,
        ".jsonl" or ".ndjson" => ImportFormat.JsonLines,
        ".xlsx" => ImportFormat.Xlsx,
        _ => null,
    };

    private ImportFileOptions? Options() =>
        FilePath is null || (Format ?? FormatOf(FilePath)) is not { } format
            ? null
            : new ImportFileOptions(format, HasHeader, Delimiter, Latin1 ? ImportEncoding.Latin1 : ImportEncoding.Utf8, SelectedSheet, EmptyTextIsNull);

    private void ResetAnalysis()
    {
        Summary = null;
        Result = null;
        ErrorLines.Clear();
        Confirmation = null;
        _awaiting = null;
    }

    private Task ReloadPreviewAsync() => HasFile && IsOpen && !IsBusy ? LoadPreviewAsync(CancellationToken.None) : Task.CompletedTask;

    private async Task LoadPreviewAsync(CancellationToken cancellationToken)
    {
        ResetAnalysis();
        if (Options() is not { } options)
        {
            Fail(Strings.ImportFormatUnknown);
            return;
        }

        IsBusy = true;
        try
        {
            var request = new ImportPreviewRequest(_owner.Session.SessionId.Value, _objectId, FilePath!, options, 5);
            var result = await _owner.RunAsync<IPreviewImportUseCase, Result<ImportPreviewDto>>(uc => uc.ExecuteAsync(request, cancellationToken));
            if (result.IsFailure)
            {
                PreviewLines.Clear();
                Mapping.Clear();
                if (!result.IsCancelled)
                {
                    Fail(Strings.Format(Strings.ImportFailed, Messages.Translate(result.Error.Message)));
                }

                return;
            }

            var preview = result.Value;
            Status = null;
            StatusIsError = false;
            if (Sheets.Count == 0 && preview.Sheets.Count > 0)
            {
                foreach (var sheet in preview.Sheets)
                {
                    Sheets.Add(sheet);
                }

                OnPropertyChanged(nameof(HasSheets));
            }

            PreviewLines.Clear();
            PreviewLines.Add(string.Join(" | ", preview.SourceColumns));
            foreach (var row in preview.Rows)
            {
                PreviewLines.Add(string.Join(" | ", row.Select(v => v ?? "NULL")));
            }

            var sources = new List<ChoiceItem> { new(string.Empty, Strings.ImportNotMapped) };
            sources.AddRange(preview.SourceColumns.Select((c, i) => new ChoiceItem(i.ToString(CultureInfo.InvariantCulture), c)));
            Mapping.Clear();
            foreach (var target in preview.TargetColumns)
            {
                var suggested = preview.SuggestedMapping.FirstOrDefault(m => m.TargetColumn == target.Name);
                var selected = suggested is null ? sources[0] : sources[suggested.SourceIndex + 1];
                Mapping.Add(new ImportMappingRowViewModel(target, sources, selected));
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Fail(string message)
    {
        StatusIsError = true;
        Status = message;
        UserNotices.Post(true, message);
    }

    private ImportRequest? BuildRequest()
    {
        if (Options() is not { } options)
        {
            return null;
        }

        var mapping = Mapping.Where(m => m.Mappable && m.Selected.Value.Length > 0)
            .Select(m => new ImportColumnMapping(int.Parse(m.Selected.Value, CultureInfo.InvariantCulture), m.Name)).ToArray();
        return new ImportRequest(
            _owner.Session.SessionId.Value, _objectId, FilePath!, options, mapping,
            ImportErrorPolicy.Partial);
    }

    /// <summary>Reads the whole file and shows the impact summary and the confirmation.</summary>
    [RelayCommand(CanExecute = nameof(CanAct), IncludeCancelCommand = true)]
    private async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        if (BuildRequest() is not { } request)
        {
            return;
        }

        ResetAnalysis();
        await RunImportAsync(request, cancellationToken);
    }

    /// <summary>Applies the file the user just confirmed.</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ConfirmImportAsync(CancellationToken cancellationToken)
    {
        if (Confirmation is not { } prompt || _awaiting is not { } request)
        {
            return;
        }

        Confirmation = null;
        _awaiting = null;
        await RunImportAsync(request with { ConfirmationToken = prompt.Token }, cancellationToken);
    }

    /// <summary>Gives up the confirmation.</summary>
    [RelayCommand]
    private void CancelImport() => ResetAnalysis();

    private async Task RunImportAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        IsBusy = true;
        StatusIsError = false;
        var applying = request.ConfirmationToken is not null;
        Status = Strings.Format(applying ? Strings.ImportRunning : Strings.ImportAnalyzing, 0);
        var progress = new Progress<OperationProgress>(p =>
        {
            if (p.Completed is { } rows && IsBusy)
            {
                Status = Strings.Format(applying ? Strings.ImportRunning : Strings.ImportAnalyzing, rows);
            }
        });
        try
        {
            var result = await _owner.RunAsync<IImportDataUseCase, Result<ImportReportDto>>(
                uc => uc.ExecuteAsync(request, progress, cancellationToken));
            if (result.IsCancelled)
            {
                Status = Strings.ImportCancelled;
                return;
            }

            if (result.IsFailure)
            {
                Fail(Strings.Format(Strings.ImportFailed, ErrorTexts.Describe(result.Error.Code, result.Error.Message)));
                return;
            }

            var report = result.Value;
            Status = null;
            if (report.InsertedLines is not null)
            {
                await ShowResultAsync(request, report);
                return;
            }
            if (report.Analysis is { } analysis)
            {
                ShowAnalysis(analysis);
            }

            if (report.Confirmation is { } needed)
            {
                _awaiting = request;
                Confirmation = new ConfirmationPromptViewModel(needed, Strings.ImportConfirmRun);
                return;
            }

            if (report.Applied)
            {
                ResetAnalysis();
                Status = Strings.Format(Strings.ImportDone, report.RowsInserted, report.RowsSkipped);
                UserNotices.Post(false, Status);
                await _reloadGrid();
                return;
            }

            StatusIsError = true;
            Status = report.FailedLine is { } line
                ? Strings.Format(Strings.ImportFailedLine, line, Messages.Translate(report.Message))
                : Strings.Format(Strings.ImportFailed, Messages.Translate(report.Message));
            UserNotices.Post(true, Status);
            if (!report.Transactional && report.RowsInserted > 0)
            {
                Status += " " + Strings.Format(Strings.ImportPartial, report.RowsInserted);
                await _reloadGrid();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    // What went in, what did not and why; the whole report can be saved.
    private async Task ShowResultAsync(ImportRequest request, ImportReportDto report)
    {
        ResetAnalysis();
        var failures = report.Failures ?? [];
        Result = new ImportResult(request, report);
        ResultLines.Clear();
        ResultLines.Add(Strings.Format(Strings.ImportResultTarget, TargetName, Path.GetFileName(request.FilePath)));
        ResultLines.Add(Strings.Format(Strings.ImportResultCounts, report.RowsRead, report.RowsInserted, failures.Count));
        if (report.Analysis is { Truncated: true })
        {
            ResultLines.Add(Strings.Format(Strings.ImportResultTruncated, report.RowsRead));
        }
        foreach (var failure in failures.Take(MaxShownFailures))
        {
            ErrorLines.Add(Strings.Format(Strings.ImportResultRow, failure.Line, failure.Column.Length == 0 ? string.Empty : failure.Column + ": ", Messages.Translate(failure.Reason)));
        }

        if (failures.Count > MaxShownFailures)
        {
            ErrorLines.Add(Strings.Format(Strings.ImportResultMore, failures.Count - MaxShownFailures));
        }

        StatusIsError = !report.Applied || failures.Count > 0;
        Status = !report.Applied
            ? Strings.Format(Strings.ImportStopped, Messages.Translate(report.Message), report.RowsInserted)
            : Strings.Format(Strings.ImportDone, report.RowsInserted, failures.Count);
        UserNotices.Post(StatusIsError, Status);
        if (report.RowsInserted > 0)
        {
            await _reloadGrid();
        }
    }

    private string TargetName => _objectId.Split('/') is { Length: > 1 } parts ? string.Join('.', parts[1..]) : _objectId;

    /// <summary>Saves the report of the last import as <c>txt</c>, <c>csv</c> or <c>xlsx</c>.</summary>
    [RelayCommand]
    private async Task SaveReportAsync(string extension)
    {
        if (Result is not { } last)
        {
            return;
        }

        var name = Path.GetFileNameWithoutExtension(last.Request.FilePath) + "-relatorio." + extension;
        if (await _owner.Files.PickReportFileAsync(name, extension, CancellationToken.None) is not { } path)
        {
            return;
        }

        var labels = new ImportReportLabels(
            [.. ResultLines], Strings.ImportReportLine, Strings.ImportReportStatus, Strings.ImportReportReason,
            Strings.ImportReportInserted, Strings.ImportReportNotInserted, Strings.ImportReportNotProcessed);
        var format = Enum.Parse<ImportReportFormat>(extension, ignoreCase: true);
        var request = new ImportReportExportRequest(_owner.Session.SessionId.Value, last.Request, last.Report, format, path, labels);
        var saved = await _owner.RunAsync<IExportImportReportUseCase, Result<Unit>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (saved.IsFailure)
        {
            Fail(Strings.Format(Strings.ImportReportFailed, Messages.Translate(saved.Error?.Message)));
            return;
        }

        StatusIsError = false;
        Status = Strings.Format(Strings.ImportReportSaved, path);
    }

    private void ShowAnalysis(ImportAnalysisDto analysis)
    {
        var text = Strings.Format(
            Strings.ImportSummary, analysis.RowsRead, analysis.RowsValid, analysis.RowsInvalid, analysis.Truncated ? Strings.ImportTruncated : string.Empty);
        if (analysis.DefaultColumns.Count > 0)
        {
            text += " " + Strings.Format(Strings.ImportDefaults, string.Join(", ", analysis.DefaultColumns));
        }

        text += " " + Strings.ImportPartialNotice;
        Summary = text;
        ErrorLines.Clear();
        foreach (var error in analysis.Errors)
        {
            ErrorLines.Add(Strings.Format(Strings.ImportErrorLine, error.Column, error.Code, error.Count, string.Join(", ", error.FirstLines)));
        }
    }
}
