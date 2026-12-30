using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>One step in the list at the side of the wizard.</summary>
/// <param name="Mark">Done, current or to come.</param>
/// <param name="Name">Name of the step.</param>
/// <param name="IsCurrent">Whether it is the step being shown.</param>
public sealed record WizardStep(string Mark, string Name, bool IsCurrent);

/// <summary>
/// The window that imports a file into a table of an open session, one step at a time: source, file, mapping, load
/// settings and confirmation. Reading, mapping and applying are the ones of <see cref="ImportViewModel"/> (RF-MDA-032).
/// </summary>
public sealed partial class ImportWizardViewModel : ViewModelBase
{
    private const int LastStep = 4;

    private readonly SessionWorkspaceViewModel _owner;
    private readonly string? _initialTable;
    private string _loadedKey = string.Empty;

    internal ImportWizardViewModel(SessionWorkspaceViewModel owner, string? tableObjectId)
    {
        _owner = owner;
        _initialTable = tableObjectId;
        _selectedFormat = Formats[0];
        ShowSteps();
    }

    /// <summary>Formats the file may have.</summary>
    public IReadOnlyList<ChoiceItem> Formats { get; } =
    [
        new(nameof(ImportFormat.Csv), "CSV"), new(nameof(ImportFormat.Tsv), "TSV"), new(nameof(ImportFormat.Xlsx), "XLSX"),
        new(nameof(ImportFormat.Json), "JSON"), new(nameof(ImportFormat.JsonLines), "JSONL"),
    ];

    /// <summary>Tables that can receive the rows.</summary>
    public ObservableCollection<ChoiceItem> Tables { get; } = [];

    /// <summary>The list of steps.</summary>
    public ObservableCollection<WizardStep> Steps { get; } = [];

    /// <summary>The connection that receives the rows.</summary>
    public string Destination => _owner.Title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSource), nameof(IsFile), nameof(IsMapping), nameof(IsLoad), nameof(IsConfirmation), nameof(IsImportConfirmation), nameof(StepTitle), nameof(IsNotLast))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand))]
    private int _step;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDelimited), nameof(IsText))]
    private ChoiceItem _selectedFormat;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileText))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private string? _filePath;

    /// <summary>Whether the first row names the columns.</summary>
    [ObservableProperty]
    private bool _hasHeader = true;

    /// <summary>Whether the text file is Latin-1 instead of UTF-8.</summary>
    [ObservableProperty]
    private bool _latin1;

    /// <summary>Column separator typed by the user; empty uses the one of the format.</summary>
    [ObservableProperty]
    private string _delimiter = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private ChoiceItem? _selectedTable;

    /// <summary>The import of the chosen file into the chosen table.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    [NotifyPropertyChangedFor(nameof(ShowFileMapping))]
    private ImportViewModel? _import;

    /// <summary>Why the tables could not be listed.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether the first step shows.</summary>
    public bool IsSource => Step == 0;

    /// <summary>Whether the file step shows.</summary>
    public bool IsFile => Step == 1;

    /// <summary>Whether the mapping step shows.</summary>
    public bool IsMapping => Step == 2;

    /// <summary>Whether the load settings show.</summary>
    public bool IsLoad => Step == 3;

    /// <summary>Whether the confirmation shows.</summary>
    public bool IsConfirmation => Step == LastStep;

    /// <summary>Whether the preview and the mapping of the chosen table show.</summary>
    public bool ShowFileMapping => IsExistingTable && Import is not null;

    /// <summary>Whether the confirmation of the import shows; a new table has to be created first.</summary>
    public bool IsImportConfirmation => IsConfirmation && !IsNewTable;

    /// <summary>Whether there is a step after this one.</summary>
    public bool IsNotLast => Step < LastStep;

    /// <summary>Name of the current step.</summary>
    public string StepTitle => StepNames()[Step];

    /// <summary>The chosen file, or that there is none.</summary>
    public string FileText => string.IsNullOrEmpty(FilePath) ? Strings.WizardNoFile : FilePath;

    /// <summary>Whether the format has a column separator.</summary>
    public bool IsDelimited => SelectedFormat.Value is nameof(ImportFormat.Csv) or nameof(ImportFormat.Tsv);

    /// <summary>Whether the format is text, with an encoding.</summary>
    public bool IsText => SelectedFormat.Value != nameof(ImportFormat.Xlsx);

    /// <summary>Lists the tables of the connection.</summary>
    public async Task LoadAsync()
    {
        LoadSchemas();
        if (await LoadTablesAsync())
        {
            SelectedTable = Tables.FirstOrDefault(t => t.Value == _initialTable);
        }
    }

    private async Task<bool> LoadTablesAsync()
    {
        var session = _owner.Session.SessionId.Value;
        var listed = await _owner.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(uc => uc.ExecuteAsync(session, CancellationToken.None));
        if (listed.IsFailure)
        {
            Status = Messages.Translate(listed.Error!.Message);
            return false;
        }

        Tables.Clear();
        foreach (var table in listed.Value)
        {
            Tables.Add(new ChoiceItem(table.ObjectId, table.Schema is null ? table.Name : table.Schema + "." + table.Name));
        }

        return true;
    }

    /// <summary>Asks for the file.</summary>
    [RelayCommand]
    private async Task BrowseAsync(CancellationToken cancellationToken)
    {
        if (await _owner.Files.PickImportFileAsync(cancellationToken) is not { } path)
        {
            return;
        }

        FilePath = path;
        if (ImportViewModel.FormatOf(path) is { } format)
        {
            SelectedFormat = Formats.First(f => f.Value == format.ToString());
        }
    }

    private bool CanBack() => Step > 0;

    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        Step--;
        ShowSteps();
    }

    private bool CanNext() => Step switch
    {
        1 => !string.IsNullOrEmpty(FilePath),
        2 => IsNewTable ? CanCreateFromMapping() : Import is not null && Import.Mapping.Any(m => m.Mappable && m.Selected.Value.Length > 0),
        LastStep => false,
        _ => true,
    };

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        Step++;
        ShowSteps();
        if (IsMapping)
        {
            await (IsNewTable ? LoadSampleAsync() : LoadPreviewAsync());
        }
        else if (IsConfirmation && IsNewTable)
        {
            await PreviewCreateAsync();
        }
        else if (IsConfirmation && Import is { } import)
        {
            await import.AnalyzeCommand.ExecuteAsync(null);
        }
    }

    /// <summary>Stops what is running, when the window closes.</summary>
    public void Stop()
    {
        Import?.AnalyzeCancelCommand.Execute(null);
        Import?.ConfirmImportCancelCommand.Execute(null);
    }

    /// <summary>Task of the last preview, observable by tests.</summary>
    public Task Previewing { get; private set; } = Task.CompletedTask;

    partial void OnSelectedTableChanged(ChoiceItem? value)
    {
        if (IsMapping && !IsNewTable)
        {
            Previewing = LoadPreviewAsync();
        }
    }

    // A new import when the file, the table or the reading settings changed; otherwise the mapping the user made stays.
    private async Task LoadPreviewAsync()
    {
        if (SelectedTable is not { } table || FilePath is not { Length: > 0 } path)
        {
            return;
        }

        var key = string.Join('\n', table.Value, path, SelectedFormat.Value, HasHeader, Latin1, Delimiter);
        if (key == _loadedKey && Import is not null)
        {
            return;
        }

        _loadedKey = key;
        var import = new ImportViewModel(_owner, table.Value, () => Task.CompletedTask)
        {
            Format = Enum.Parse<ImportFormat>(SelectedFormat.Value),
            Delimiter = IsDelimited && Delimiter.Length > 0 ? Delimiter[0] : null,
            HasHeader = HasHeader,
            Latin1 = Latin1,
        };
        Import = import;
        await import.LoadFileAsync(path, CancellationToken.None);
        NextCommand.NotifyCanExecuteChanged();
    }

    private static string[] StepNames() =>
        [Strings.WizardSource, Strings.WizardFile, Strings.WizardMapping, Strings.WizardLoad, Strings.WizardConfirm];

    private void ShowSteps()
    {
        Steps.Clear();
        var names = StepNames();
        for (var i = 0; i < names.Length; i++)
        {
            Steps.Add(new WizardStep(i < Step ? "✓" : i == Step ? "→" : "⋯", names[i], i == Step));
        }
    }
}
