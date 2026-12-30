using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A column of the table being created.</summary>
public sealed partial class AdminColumnRowViewModel : ViewModelBase
{
    /// <summary>Column name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Portable type.</summary>
    [ObservableProperty]
    private ChoiceItem _type = AdminActionViewModel.TypeChoices[0];

    /// <summary>Maximum length of a text column; empty for unlimited.</summary>
    [ObservableProperty]
    private string _length = string.Empty;

    /// <summary>Whether it is part of the primary key.</summary>
    [ObservableProperty]
    private bool _primaryKey;

    /// <summary>Whether it rejects NULL.</summary>
    [ObservableProperty]
    private bool _notNull;
}

/// <summary>
/// One administrative action on the explorer's selected object (RF-MDA-012 to RF-MDA-015, CA-MDA-007, ADR-MDA-020):
/// the form, then the exact script with its target and risk, then a confirmed run. Nothing runs without the preview.
/// </summary>
public sealed partial class AdminActionViewModel : ViewModelBase
{
    /// <summary>Progress of the preview and of the execution.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Choices of the portable column types.</summary>
    internal static readonly IReadOnlyList<ChoiceItem> TypeChoices =
        [.. Enum.GetValues<AdminColumnType>().Select(t => new ChoiceItem(t.ToString(), t.ToString()))];

    private readonly SessionWorkspaceViewModel _owner;
    private readonly MetadataNodeViewModel? _node;
    private AdminPreviewDto? _preview;

    internal AdminActionViewModel(SessionWorkspaceViewModel owner, MetadataNodeViewModel? node, AdminActionKind kind)
    {
        _owner = owner;
        _node = node;
        Kind = kind;
        Title = kind switch
        {
            AdminActionKind.CreateTable => Strings.AdminCreateTable,
            AdminActionKind.RenameTable => Strings.AdminRenameTable,
            AdminActionKind.TruncateTable => Strings.AdminTruncateTable,
            AdminActionKind.DropTable => Strings.AdminDropTable,
            AdminActionKind.CreateSchema => Strings.AdminCreateSchema,
            AdminActionKind.DropSchema => Strings.AdminDropSchema,
            AdminActionKind.DropView => Strings.AdminDropView,
            AdminActionKind.DropObject => Strings.AdminDropObject,
            AdminActionKind.RefreshMaterializedView => Strings.AdminRefreshView,
            AdminActionKind.CreateIndex => Strings.AdminCreateIndex,
            AdminActionKind.CreateSequence => Strings.AdminCreateSequence,
            AdminActionKind.AlterSequence => Strings.AdminAlterSequence,
            AdminActionKind.VacuumTable => Strings.VacuumTable,
            AdminActionKind.VacuumDatabase => Strings.VacuumDatabase,
            _ => Strings.AdminDropIndex,
        };
        if (kind == AdminActionKind.CreateTable)
        {
            Columns.Add(new AdminColumnRowViewModel { Name = "id", PrimaryKey = true, NotNull = true });
        }
        else if (kind == AdminActionKind.RenameTable)
        {
            _name = node!.Object.Name;
        }
    }

    /// <summary>The action.</summary>
    public AdminActionKind Kind { get; }

    /// <summary>Title of the panel.</summary>
    public string Title { get; }

    /// <summary>Whether the form asks for a name (everything but truncate and drop table).</summary>
    public bool NeedsName => Kind is AdminActionKind.CreateTable or AdminActionKind.CreateSchema or AdminActionKind.RenameTable or AdminActionKind.CreateIndex or AdminActionKind.DropIndex or AdminActionKind.CreateSequence;

    /// <summary>Whether the form lists the columns of the new table.</summary>
    public bool NeedsColumns => Kind == AdminActionKind.CreateTable;

    /// <summary>Whether the form asks for the columns of the new index.</summary>
    public bool NeedsIndexColumns => Kind == AdminActionKind.CreateIndex;

    /// <summary>Label of the name field.</summary>
    public string NameLabel => Kind switch
    {
        AdminActionKind.RenameTable => Strings.AdminNewName,
        AdminActionKind.CreateIndex or AdminActionKind.DropIndex => Strings.AdminIndexName,
        _ => Strings.AdminName,
    };

    /// <summary>The name the user typed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(RunDirectCommand))]
    private string _name = string.Empty;

    /// <summary>Columns of the new index, separated by commas.</summary>
    [ObservableProperty]
    private string _indexColumns = string.Empty;

    /// <summary>Whether the new index is unique.</summary>
    [ObservableProperty]
    private bool _unique;

    /// <summary>Columns of the new table.</summary>
    public ObservableCollection<AdminColumnRowViewModel> Columns { get; } = [];

    /// <summary>The exact script that will run, once previewed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScript))]
    private string? _script;

    /// <summary>Warnings of the dialect about this action.</summary>
    public ObservableCollection<string> Notes { get; } = [];

    /// <summary>The question that precedes the run: target, danger and environment.</summary>
    [ObservableProperty]
    private ConfirmationPromptViewModel? _confirmation;

    /// <summary>Result or failure of the last step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a step is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Whether the action finished and the panel can be closed.</summary>
    [ObservableProperty]
    private bool _isDone;

    /// <summary>Whether the script is shown.</summary>
    public bool HasScript => !string.IsNullOrEmpty(Script);

    /// <summary>Whether <see cref="Status"/> has text.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>The column types to choose from.</summary>
    public IReadOnlyList<ChoiceItem> Types => TypeChoices;

    /// <summary>Label.</summary>
    public string PreviewText => Strings.AdminPreview;

    /// <summary>Label.</summary>
    public string ScriptTitle => Strings.AdminScriptTitle;

    /// <summary>Label.</summary>
    public string RunText => Strings.AdminRun;

    /// <summary>Label.</summary>
    public string CancelText => Strings.AdminCancel;

    /// <summary>Label.</summary>
    public string AddColumnText => Strings.AdminAddColumn;

    /// <summary>Label.</summary>
    public string RemoveColumnText => Strings.AdminRemoveColumn;

    /// <summary>Label.</summary>
    public string ColumnNameText => Strings.AdminColumnName;

    /// <summary>Label.</summary>
    public string PrimaryKeyText => Strings.AdminColumnPk;

    /// <summary>Label.</summary>
    public string NotNullText => Strings.AdminColumnNotNull;

    /// <summary>Label.</summary>
    public string LengthText => Strings.AdminColumnLength;

    /// <summary>Label.</summary>
    public string IndexColumnsText => Strings.AdminIndexColumns;

    /// <summary>Label.</summary>
    public string UniqueText => Strings.AdminUnique;

    /// <summary>Starts the preview straight away when the action needs no input.</summary>
    internal Task StartAsync() => NeedsSequence ? LoadSequenceAsync() : NeedsName ? Task.CompletedTask : PreviewAsync();

    /// <summary>Adds a column to the new table.</summary>
    [RelayCommand]
    private void AddColumn() => Columns.Add(new AdminColumnRowViewModel());

    /// <summary>Removes a column of the new table.</summary>
    [RelayCommand]
    private void RemoveColumn(AdminColumnRowViewModel column) => Columns.Remove(column);

    private AdminActionRequest Request(string? token = null)
    {
        var columns = Columns.Select(c => new AdminColumnSpec(
            c.Name, Enum.Parse<AdminColumnType>(c.Type.Value),
            int.TryParse(c.Length, out var length) ? length : null, null, null, !c.NotNull && !c.PrimaryKey, c.PrimaryKey)).ToArray();
        var indexColumns = IndexColumns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new AdminActionRequest(
            _owner.Session.SessionId.Value, Kind, _node?.Object.Id ?? string.Empty,
            Kind == AdminActionKind.VacuumDatabase ? _owner.Profile.Name : NeedsName ? Name : null,
            NeedsColumns ? columns : null, NeedsIndexColumns ? indexColumns : null, Unique, token)
        {
            Sequence = NeedsSequence ? SequenceOfForm() : null,
        };
    }

    private void ResetPreview()
    {
        _preview = null;
        Script = null;
        Notes.Clear();
        Confirmation = null;
    }

    /// <summary>Builds the script and shows it with the target and the risk; nothing runs yet.</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task PreviewAsync()
    {
        ResetPreview();
        IsBusy = true;
        Status = null;
        using var progress = Operation.Begin(Strings.ItemWaitingServer, cancellable: false);
        try
        {
            if (NeedsSequence && !SequenceIsValid())
            {
                StatusIsError = true;
                Status = Strings.AdminSequenceNumbers;
                return;
            }

            var request = Request();
            var result = await _owner.RunAsync<IPreviewAdminActionUseCase, Result<AdminPreviewDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
            if (result.IsFailure)
            {
                Fail(result.Error);
                return;
            }

            _preview = result.Value;
            Script = _preview.Script;
            foreach (var note in _preview.Notes)
            {
                Notes.Add(NoteText(note));
            }

            if (_preview.Blocked)
            {
                StatusIsError = true;
                Status = Strings.AdminBlocked;
                return;
            }

            // A vacuum is confirmed like the other actions, but it changes neither structure nor rows.
            Confirmation = new ConfirmationPromptViewModel(_preview.Confirmation!,
                question: Kind is AdminActionKind.VacuumTable or AdminActionKind.VacuumDatabase ? Strings.ConfirmVacuum : null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Renaming needs a name, and another one than the table has.
    private bool CanAct() => !IsBusy && !IsDone
        && (Kind != AdminActionKind.RenameTable || (!string.IsNullOrWhiteSpace(Name) && Name.Trim() != _node!.Object.Name));

    partial void OnIsBusyChanged(bool value) => NotifyCanAct();

    partial void OnIsDoneChanged(bool value) => NotifyCanAct();

    private void NotifyCanAct()
    {
        PreviewCommand.NotifyCanExecuteChanged();
        RunDirectCommand.NotifyCanExecuteChanged();
    }

    // The script on screen is of the old name.
    partial void OnNameChanged(string value)
    {
        if (Kind == AdminActionKind.RenameTable && _preview is not null)
        {
            ResetPreview();
            Status = null;
        }
    }

    /// <summary>Runs without stopping to show the script; the preview still decides whether it may run.</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task RunDirectAsync()
    {
        await PreviewAsync();
        await RunAsync();
    }

    /// <summary>Runs the script the user just saw.</summary>
    [RelayCommand]
    private async Task RunAsync()
    {
        if (_preview?.Confirmation is not { } confirmation)
        {
            return;
        }

        IsBusy = true;
        Status = null;
        using var progress = Operation.Begin(Strings.ItemWaitingServer, cancellable: false);
        try
        {
            var request = Request(confirmation.Token);
            var result = await _owner.RunAsync<IExecuteAdminActionUseCase, Result<AdminResultDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
            if (result.IsCancelled)
            {
                return;
            }

            if (result.IsFailure)
            {
                Fail(result.Error);
                return;
            }

            var outcome = result.Value;
            if (outcome.Confirmation is not null)
            {
                // The script changed since the preview (or the token expired): show it again.
                ResetPreview();
                if (!NeedsName)
                {
                    // There is no button to ask for the script again.
                    await PreviewAsync();
                }

                StatusIsError = true;
                Status = Strings.AdminExpired;
                UserNotices.Post(true, Status);
                return;
            }

            if (!outcome.Applied)
            {
                StatusIsError = true;
                Status = FailureText(outcome.ErrorKind, Messages.Translate(outcome.Message));
                UserNotices.Post(true, Status);
                Confirmation = null;
                return;
            }

            Confirmation = null;
            IsDone = true;
            StatusIsError = false;
            Status = Strings.AdminDone;
            UserNotices.Post(false, Status);
            // Vacuum changes no name and no structure: the explorer stays as it is.
            if (Kind is not (AdminActionKind.VacuumTable or AdminActionKind.VacuumDatabase))
            {
                await _owner.AfterAdminActionAsync(_node!, Kind);
            }

            _owner.CloseAdmin();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Gives up the confirmation; nothing ran.</summary>
    [RelayCommand]
    private void CancelRun()
    {
        ResetPreview();
        Close();
    }

    /// <summary>Closes the panel.</summary>
    [RelayCommand]
    private void Close() => _owner.CloseAdmin();

    private void Fail(Error error)
    {
        StatusIsError = true;
        Status = FailureText(AdminErrorKind.Of(error), Messages.Translate(error.Message));
        UserNotices.Post(true, Status);
    }

    private static string FailureText(string? kind, string? message) => kind switch
    {
        "permission" => Strings.Format(Strings.AdminErrPermission, message),
        "dependency" => Strings.Format(Strings.AdminErrDependency, message),
        "exists" => Strings.Format(Strings.AdminErrExists, message),
        "not_found" => Strings.Format(Strings.AdminErrNotFound, message),
        "unsupported" => Strings.Format(Strings.AdminErrUnsupported, message),
        _ => Strings.Format(Strings.AdminFailed, message),
    };

    private static string NoteText(string code) => code switch
    {
        "sqlite_truncate_is_delete" => Strings.AdminNoteSqliteTruncate,
        "truncate_is_delete" => Strings.AdminNoteTruncateIsDelete,
        "implicit_commit" => Strings.AdminNoteImplicitCommit,
        "rename_dependents" => Strings.AdminNoteRenameDependents,
        "case_sensitive" => Strings.AdminNoteCaseSensitive,
        "no_offset" => Strings.AdminNoteNoOffset,
        "refresh_locks" => Strings.AdminNoteRefreshLocks,
        "sequence_first_value" => Strings.AdminNoteSequenceFirstValue,
        "vacuum_statistics_only" => Strings.VacuumStatisticsOnly,
        _ => code,
    };
}
