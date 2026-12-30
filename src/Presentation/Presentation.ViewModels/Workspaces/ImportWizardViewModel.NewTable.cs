using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A column of the table the wizard is going to create, taken from a column of the file.</summary>
public sealed partial class NewColumnRowViewModel : ViewModelBase
{
    internal NewColumnRowViewModel(int sourceIndex, string name, (AdminColumnType Type, int? Precision, int? Scale) guess)
    {
        SourceIndex = sourceIndex;
        _name = name;
        _type = AdminActionViewModel.TypeChoices.First(t => t.Value == guess.Type.ToString());
        Precision = guess.Precision;
        Scale = guess.Scale;
    }

    internal int SourceIndex { get; }

    internal int? Precision { get; }

    internal int? Scale { get; }

    /// <summary>Whether the column is created and filled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseNotNull), nameof(WarnsEmpty))]
    private bool _include = true;

    /// <summary>Name in the table.</summary>
    [ObservableProperty]
    private string _name;

    /// <summary>Portable type.</summary>
    [ObservableProperty]
    private ChoiceItem _type;

    /// <summary>Whether it is part of the primary key.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseNotNull), nameof(WarnsEmpty))]
    private bool _primaryKey;

    /// <summary>Whether the column refuses NULL; a primary key always does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarnsEmpty))]
    private bool _notNull;

    /// <summary>Whether the sample of the file has empty values in this column.</summary>
    public bool HasEmpty { get; internal init; }

    /// <summary>Whether NOT NULL can still be chosen.</summary>
    public bool CanChooseNotNull => Include && !PrimaryKey;

    /// <summary>Whether to warn that rows with no value will not go in.</summary>
    public bool WarnsEmpty => Include && NotNull && HasEmpty;

    partial void OnPrimaryKeyChanged(bool value) => NotNull = value;
}

/// <summary>Importing into a table that does not exist yet: it is created first, through the administration actions (ADR-MDA-020).</summary>
public sealed partial class ImportWizardViewModel
{
    private const int SampleRows = 10_000;
    private string _sampleKey = string.Empty;
    private ConfirmationRequestDto? _createConfirmation;

    /// <summary>Whether the rows go into a table still to be created.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExistingTable), nameof(IsImportConfirmation), nameof(ShowFileMapping))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private bool _isNewTable;

    /// <summary>The other choice.</summary>
    public bool IsExistingTable
    {
        get => !IsNewTable;
        set => IsNewTable = !value;
    }

    /// <summary>Schemas that can receive the new table.</summary>
    public ObservableCollection<ChoiceItem> Schemas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private ChoiceItem? _selectedSchema;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private string _newTableName = string.Empty;

    /// <summary>Columns of the new table.</summary>
    public ObservableCollection<NewColumnRowViewModel> NewColumns { get; } = [];

    /// <summary>The column types to choose from.</summary>
    public IReadOnlyList<ChoiceItem> ColumnTypes => AdminActionViewModel.TypeChoices;

    /// <summary>The script that creates the table, shown before it runs.</summary>
    [ObservableProperty]
    private string? _createScript;

    /// <summary>What is asked before creating.</summary>
    [ObservableProperty]
    private string? _createQuestion;

    private void LoadSchemas()
    {
        Schemas.Clear();
        foreach (var node in _owner.Objects.Where(n => n.Object.Kind == DatabaseObjectKind.Schema))
        {
            Schemas.Add(new ChoiceItem(node.Object.Id, node.Object.Name));
        }

        SelectedSchema = Schemas.FirstOrDefault(s => s.Label is "public" or "dbo" or "main") ?? Schemas.FirstOrDefault();
    }

    private bool CanCreateFromMapping() =>
        SelectedSchema is not null && !string.IsNullOrWhiteSpace(NewTableName) && NewColumns.Any(c => c.Include);

    partial void OnIsNewTableChanged(bool value)
    {
        CreateScript = null;
        CreateQuestion = null;
        if (value && IsMapping)
        {
            Previewing = LoadSampleAsync();
        }
        else if (!value && IsMapping)
        {
            Previewing = LoadPreviewAsync();
        }
    }

    // The columns and their suggested types, from the first rows of the file.
    private async Task LoadSampleAsync()
    {
        if (FilePath is not { Length: > 0 } path)
        {
            return;
        }

        var key = string.Join('\n', path, SelectedFormat.Value, HasHeader, Latin1, Delimiter);
        if (key == _sampleKey)
        {
            NextCommand.NotifyCanExecuteChanged();
            return;
        }

        var options = new ImportFileOptions(
            Enum.Parse<ImportFormat>(SelectedFormat.Value), HasHeader, IsDelimited && Delimiter.Length > 0 ? Delimiter[0] : null,
            Latin1 ? ImportEncoding.Latin1 : ImportEncoding.Utf8);
        var request = new ImportPreviewRequest(_owner.Session.SessionId.Value, string.Empty, path, options, SampleRows);
        var result = await _owner.RunAsync<IPreviewImportUseCase, Result<ImportPreviewDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
        NewColumns.Clear();
        if (result.IsFailure)
        {
            Status = Strings.Format(Strings.ImportFailed, Messages.Translate(result.Error!.Message));
            return;
        }

        Status = null;
        _sampleKey = key;
        var preview = result.Value;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < preview.SourceColumns.Count; i++)
        {
            var index = i;
            var name = preview.SourceColumns[i].Trim();
            name = name.Length == 0 ? "coluna" + (i + 1).ToString(CultureInfo.InvariantCulture) : name;
            for (var n = 2; !used.Add(name); n++)
            {
                name = preview.SourceColumns[i].Trim() + "_" + n.ToString(CultureInfo.InvariantCulture);
            }

            var values = preview.Rows.Select(r => index < r.Count ? r[index] : null).ToArray();
            var row = new NewColumnRowViewModel(i, name, ColumnTypeGuess.Of(values)) { HasEmpty = values.Any(string.IsNullOrEmpty) };
            row.PropertyChanged += (_, _) => NextCommand.NotifyCanExecuteChanged();
            NewColumns.Add(row);
        }

        if (NewTableName.Length == 0)
        {
            NewTableName = Path.GetFileNameWithoutExtension(path).Replace('-', '_').Replace(' ', '_');
        }

        NextCommand.NotifyCanExecuteChanged();
    }

    private AdminActionRequest CreateRequest(string? token = null) => new(
        _owner.Session.SessionId.Value, AdminActionKind.CreateTable, SelectedSchema!.Value, NewTableName.Trim(),
        [.. NewColumns.Where(c => c.Include).Select(c => new AdminColumnSpec(
            c.Name.Trim(), Enum.Parse<AdminColumnType>(c.Type.Value), null,
            c.Type.Value == nameof(AdminColumnType.Decimal) ? c.Precision ?? 18 : null,
            c.Type.Value == nameof(AdminColumnType.Decimal) ? c.Scale ?? 4 : null,
            !(c.NotNull || c.PrimaryKey), c.PrimaryKey))],
        ConfirmationToken: token);

    private async Task PreviewCreateAsync()
    {
        _createConfirmation = null;
        CreateScript = null;
        CreateQuestion = null;
        var request = CreateRequest();
        var result = await _owner.RunAsync<IPreviewAdminActionUseCase, Result<AdminPreviewDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (result.IsFailure)
        {
            Status = Messages.Translate(result.Error!.Message);
            return;
        }

        CreateScript = result.Value.Script;
        if (result.Value.Blocked)
        {
            Status = Strings.AdminBlocked;
            return;
        }

        Status = null;
        _createConfirmation = result.Value.Confirmation;
        CreateQuestion = _createConfirmation is null ? null : new ConfirmationPromptViewModel(_createConfirmation).Message;
    }

    /// <summary>Creates the table the user just saw, then analyses the import into it.</summary>
    [RelayCommand]
    private async Task CreateTableAsync()
    {
        if (_createConfirmation is not { } confirmation || SelectedSchema is not { } schema)
        {
            return;
        }

        var request = CreateRequest(confirmation.Token);
        _createConfirmation = null;
        CreateQuestion = null;
        var result = await _owner.RunAsync<IExecuteAdminActionUseCase, Result<AdminResultDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (result.IsFailure || !result.Value.Applied)
        {
            if (result.IsSuccess && result.Value.Confirmation is not null)
            {
                await PreviewCreateAsync();
                Status = Strings.AdminExpired;
                return;
            }

            Status = result.IsFailure ? Messages.Translate(result.Error?.Message) : result.Value.Message;
            UserNotices.Post(true, Status ?? string.Empty);
            return;
        }

        var name = NewTableName.Trim();
        var sources = NewColumns.Where(c => c.Include).Select(c => (Name: c.Name.Trim(), c.SourceIndex)).ToArray();
        if (_owner.Objects.FirstOrDefault(n => n.Object.Id == schema.Value) is { } node)
        {
            await _owner.AfterAdminActionAsync(node, AdminActionKind.CreateTable);
        }

        await LoadTablesAsync();
        var created = Tables.FirstOrDefault(t => t.Label == schema.Label + "." + name) ?? Tables.FirstOrDefault(t => t.Label == name);
        if (created is null)
        {
            Status = Strings.WizardCreatedNotFound;
            return;
        }

        // From here on it is an ordinary import into an existing table.
        _loadedKey = string.Empty;
        CreateScript = null;
        IsNewTable = false;
        SelectedTable = created;
        await LoadPreviewAsync();
        if (Import is not { } import)
        {
            return;
        }

        foreach (var row in import.Mapping.Where(m => m.Mappable))
        {
            var from = sources.Where(s => string.Equals(s.Name, row.Name, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.SourceIndex.ToString(CultureInfo.InvariantCulture)).FirstOrDefault() ?? string.Empty;
            row.Selected = row.Sources.First(s => s.Value == from);
        }

        Status = Strings.WizardCreated;
        await import.AnalyzeCommand.ExecuteAsync(null);
    }
}
