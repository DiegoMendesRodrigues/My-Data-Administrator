using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// Export of a table or of the result of a query to a file (RF-MDA-031, ADR-MDA-019). The rows go from the
/// server to the file without passing through the grid, so the whole table is exported, not the page shown.
/// </summary>
public sealed partial class ExportViewModel : ViewModelBase
{
    private readonly SessionWorkspaceViewModel _owner;
    private readonly Func<ExportRequest?> _source;
    private readonly string _suggestedName;

    internal ExportViewModel(SessionWorkspaceViewModel owner, string suggestedName, Func<ExportRequest?> source)
    {
        _owner = owner;
        _suggestedName = suggestedName;
        _source = source;
    }

    /// <summary>Whether CSV and TSV start with the column names.</summary>
    [ObservableProperty]
    private bool _header = true;

    /// <summary>Whether CSV and TSV start with a UTF-8 byte order mark.</summary>
    [ObservableProperty]
    private bool _bom = true;

    /// <summary>Whether text that a spreadsheet would run as a formula is protected.</summary>
    [ObservableProperty]
    private bool _protectFormulas = true;

    /// <summary>Whether an export is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private bool _isExporting;

    /// <summary>Progress, result or failure of the last export.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether <see cref="Status"/> has text.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Label.</summary>
    public string ExportText => Strings.ExportButton;

    /// <summary>Label.</summary>
    public string HeaderText => Strings.ExportHeader;

    /// <summary>Label.</summary>
    public string BomText => Strings.ExportBom;

    /// <summary>Label.</summary>
    public string ProtectText => Strings.ExportProtect;

    /// <summary>Label.</summary>
    public string CancelText => Strings.ExportCancel;

    private bool CanExport() => !IsExporting;

    partial void OnIsExportingChanged(bool value) => ExportCommand.NotifyCanExecuteChanged();

    /// <summary>Asks for the file and exports to it.</summary>
    [RelayCommand(CanExecute = nameof(CanExport), IncludeCancelCommand = true)]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        var template = _source();
        if (template is null)
        {
            return;
        }

        var choice = await _owner.Files.PickExportFileAsync(_suggestedName, cancellationToken);
        if (choice is null)
        {
            return;
        }

        var request = template with
        {
            Format = choice.Format,
            FilePath = choice.Path,
            Overwrite = true,
            Options = new ExportOptions(Header, Bom, ProtectFormulas, template.Options.InsertTarget),
        };
        IsExporting = true;
        StatusIsError = false;
        Status = Strings.Format(Strings.ExportRunning, 0);
        var progress = new Progress<OperationProgress>(p =>
        {
            if (p.Completed is { } rows && IsExporting)
            {
                Status = Strings.Format(Strings.ExportRunning, rows);
            }
        });
        try
        {
            var result = await _owner.RunAsync<IExportDataUseCase, Result<ExportReportDto>>(
                uc => uc.ExecuteAsync(request, progress, cancellationToken));
            if (result.IsCancelled)
            {
                Status = Strings.ExportCancelled;
                UserNotices.Post(false, Status);
                return;
            }

            if (result.IsFailure)
            {
                StatusIsError = true;
                Status = Strings.Format(Strings.ExportFailed, result.Error.Message);
                UserNotices.Post(true, Status);
                return;
            }

            var report = result.Value;
            var text = Strings.Format(Strings.ExportDone, report.RowsWritten, report.Bytes / 1024);
            if (report.Truncated)
            {
                text += " " + Strings.Format(Strings.ExportDoneTruncated, report.RowsWritten);
            }

            if (report.Warnings.Count > 0)
            {
                text += " " + Strings.Format(
                    Strings.ExportWarnings,
                    report.Warnings.Sum(w => w.Count),
                    string.Join(", ", report.Warnings.Select(w => w.Column + " (" + w.Kind + ")").Distinct()));
            }

            Status = text;
            UserNotices.Post(StatusIsError, Status);
        }
        finally
        {
            IsExporting = false;
        }
    }
}
