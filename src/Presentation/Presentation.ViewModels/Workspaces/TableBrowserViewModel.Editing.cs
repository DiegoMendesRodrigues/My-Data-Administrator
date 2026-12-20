using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>One cell of the row being edited.</summary>
public sealed partial class FieldEditViewModel : ViewModelBase
{
    internal FieldEditViewModel(string name, string typeText, bool editable, bool isKey, string originalText, bool originalIsNull)
    {
        Name = name;
        TypeText = typeText;
        IsEditable = editable;
        IsKey = isKey;
        OriginalText = originalText;
        OriginalIsNull = originalIsNull;
        _text = originalText;
        _isNull = originalIsNull;
    }

    /// <summary>Column name.</summary>
    public string Name { get; }

    /// <summary>Type and notes shown beside the name.</summary>
    public string TypeText { get; }

    /// <summary>Whether the user can change it.</summary>
    public bool IsEditable { get; }

    /// <summary>Whether it is part of the primary key.</summary>
    public bool IsKey { get; }

    /// <summary>Text when the row was read (invariant, ISO for dates).</summary>
    internal string OriginalText { get; }

    /// <summary>Whether the value was NULL when read.</summary>
    internal bool OriginalIsNull { get; }

    /// <summary>The text the user typed.</summary>
    [ObservableProperty]
    private string _text;

    /// <summary>Whether the value is NULL.</summary>
    [ObservableProperty]
    private bool _isNull;

    /// <summary>Whether it differs from what was read.</summary>
    internal bool IsChanged => IsNull != OriginalIsNull || (!IsNull && Text != OriginalText);

    /// <summary>Label.</summary>
    public string NullText => Strings.EditSetNull;
}

/// <summary>A change waiting for "Save".</summary>
public sealed class PendingChangeViewModel : ViewModelBase
{
    internal PendingChangeViewModel(RowChangeDto change, string rowKey, string summary)
    {
        Change = change;
        RowKey = rowKey;
        Summary = summary;
    }

    /// <summary>What goes to the use case.</summary>
    internal RowChangeDto Change { get; }

    /// <summary>Identity of the row (its key as text), to replace an earlier change of the same row.</summary>
    internal string RowKey { get; }

    /// <summary>One line describing the change.</summary>
    public string Summary { get; }

    /// <summary>Label.</summary>
    public string RemoveText => Strings.EditRemove;
}

/// <summary>Editing of an opened table (RF-MDA-031, ADR-MDA-018): pending changes, an explicit save and the confirmation.</summary>
public sealed partial class TableBrowserViewModel
{
    private ApplyDataChangesRequest? _awaiting;
    private RowChangeKind? _editKind;
    private IReadOnlyList<object?>? _editKey;
    private string _editRowKey = string.Empty;

    /// <summary>Import of a file into this table.</summary>
    public ImportViewModel Import { get; }

    /// <summary>Whether a file can be imported into this table (a table, on a connection that is not read-only).</summary>
    public bool CanImport => _isTable && !_owner.Profile.ReadOnly;

    /// <summary>Whether the rows of this table can be changed.</summary>
    [ObservableProperty]
    private bool _canEdit;

    /// <summary>Why the grid is read-only, when it is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditNotice))]
    private string? _editNotice;

    /// <summary>Whether the row form is open.</summary>
    [ObservableProperty]
    private bool _isEditing;

    /// <summary>Title of the row form.</summary>
    [ObservableProperty]
    private string _editTitle = string.Empty;

    /// <summary>Result of the last edit action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditStatus))]
    private string? _editStatus;

    /// <summary>Whether <see cref="EditStatus"/> is a failure.</summary>
    [ObservableProperty]
    private bool _editStatusIsError;

    /// <summary>Whether a save is running.</summary>
    [ObservableProperty]
    private bool _isSaving;

    /// <summary>The question shown before the changes are applied.</summary>
    [ObservableProperty]
    private ConfirmationPromptViewModel? _confirmation;

    /// <summary>The cells of the row being edited.</summary>
    public ObservableCollection<FieldEditViewModel> Fields { get; } = [];

    /// <summary>Changes waiting for "Save".</summary>
    public ObservableCollection<PendingChangeViewModel> Pending { get; } = [];

    /// <summary>Whether there are changes waiting.</summary>
    public bool HasPending => Pending.Count > 0;

    /// <summary>Whether <see cref="EditNotice"/> has text.</summary>
    public bool HasEditNotice => !string.IsNullOrEmpty(EditNotice);

    /// <summary>Whether <see cref="EditStatus"/> has text.</summary>
    public bool HasEditStatus => !string.IsNullOrEmpty(EditStatus);

    /// <summary>Label.</summary>
    public string EditRowText => Strings.EditEditRow;

    /// <summary>Label.</summary>
    public string NewRowText => Strings.EditNewRow;

    /// <summary>Label.</summary>
    public string DeleteRowText => Strings.EditDeleteRow;

    /// <summary>Label.</summary>
    public string DiscardText => Strings.EditDiscardAll;

    /// <summary>Label.</summary>
    public string SaveText => Strings.Format(Strings.EditSave, Pending.Count);

    /// <summary>Label.</summary>
    public string ApplyEditText => Strings.EditApply;

    /// <summary>Label.</summary>
    public string CancelEditText => Strings.EditCancel;

    /// <summary>Label.</summary>
    public string PendingTitle => Strings.EditPendingTitle;

    /// <summary>Hint about the text formats.</summary>
    public string FieldHint => Strings.EditFieldHint;

    private ResultGridViewModel SelectedGrid => Grid;

    private Task RefuseWhilePending()
    {
        EditStatus = Strings.EditSaveOrDiscard;
        EditStatusIsError = true;
        return Task.CompletedTask;
    }

    private void UpdateEditability()
    {
        var hasKey = _columns?.Any(c => c.IsPrimaryKey) == true;
        if (!_isTable)
        {
            (CanEdit, EditNotice) = (false, Strings.EditNotTable);
        }
        else if (_owner.Profile.ReadOnly)
        {
            (CanEdit, EditNotice) = (false, Strings.EditReadOnlyProfile);
        }
        else if (!hasKey)
        {
            (CanEdit, EditNotice) = (false, Strings.EditNoKey);
        }
        else
        {
            (CanEdit, EditNotice) = (true, null);
        }
    }

    private static string EditText(object? value) => value switch
    {
        null => string.Empty,
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static bool IsEditableKind(BrowseValueKind kind) => kind is not (BrowseValueKind.Binary or BrowseValueKind.Other);

    private IReadOnlyList<object?>? KeyOf(IReadOnlyList<object?> raw)
    {
        if (_columns is null)
        {
            return null;
        }

        var key = new List<object?>();
        for (var i = 0; i < _columns.Count; i++)
        {
            if (_columns[i].IsPrimaryKey)
            {
                key.Add(raw[i]);
            }
        }

        return key;
    }

    private static string KeyText(IReadOnlyList<object?> key) => string.Join(", ", key.Select(EditText));

    private void OpenForm(string title, RowChangeKind kind, IReadOnlyList<object?>? raw)
    {
        Fields.Clear();
        for (var i = 0; i < _columns!.Count; i++)
        {
            var column = _columns[i];
            var editable = IsEditableKind(column.Kind) && (kind == RowChangeKind.Insert || !column.IsPrimaryKey);
            var note = column.IsPrimaryKey && kind != RowChangeKind.Insert
                ? Strings.EditKeyReadOnly
                : IsEditableKind(column.Kind) ? column.DataType ?? string.Empty : Strings.EditNotEditable;
            var value = raw?[i];
            Fields.Add(new FieldEditViewModel(
                column.Name, note, editable, column.IsPrimaryKey, EditText(value), raw is not null && value is null));
        }

        _editKind = kind;
        _editKey = raw is null ? null : KeyOf(raw);
        _editRowKey = _editKey is null ? string.Empty : KeyText(_editKey);
        EditTitle = title;
        IsEditing = true;
        EditStatus = null;
    }

    /// <summary>Opens the selected row in the form.</summary>
    [RelayCommand]
    private void EditSelected()
    {
        if (!CanEdit || _columns is null)
        {
            return;
        }

        if (SelectedGrid.SelectedRow?.Raw is not { } raw)
        {
            EditStatus = Strings.EditSelectRow;
            EditStatusIsError = true;
            return;
        }

        OpenForm(Strings.Format(Strings.EditSummaryUpdate, KeyText(KeyOf(raw)!), string.Empty).TrimEnd(' ', ':'), RowChangeKind.Update, raw);
    }

    /// <summary>Opens an empty form for a new row.</summary>
    [RelayCommand]
    private void NewRow()
    {
        if (CanEdit && _columns is not null)
        {
            OpenForm(Strings.EditNewRow, RowChangeKind.Insert, null);
        }
    }

    /// <summary>Marks the selected row for deletion.</summary>
    [RelayCommand]
    private void DeleteSelected()
    {
        if (!CanEdit || _columns is null)
        {
            return;
        }

        if (SelectedGrid.SelectedRow?.Raw is not { } raw)
        {
            EditStatus = Strings.EditSelectRow;
            EditStatusIsError = true;
            return;
        }

        var key = KeyOf(raw)!;
        AddPending(new PendingChangeViewModel(
            new RowChangeDto(RowChangeKind.Delete, key, []), KeyText(key), Strings.Format(Strings.EditSummaryDelete, KeyText(key))));
    }

    /// <summary>Adds the form to the pending changes.</summary>
    [RelayCommand]
    private void ApplyEdit()
    {
        if (_editKind is not { } kind)
        {
            return;
        }

        var cells = new List<CellEditDto>();
        foreach (var field in Fields.Where(f => f.IsEditable))
        {
            if (kind == RowChangeKind.Insert)
            {
                // An empty field is left out, so that the column takes its default (identity, sequence).
                if (field.IsNull)
                {
                    cells.Add(new CellEditDto(field.Name, null));
                }
                else if (field.Text.Length > 0)
                {
                    cells.Add(new CellEditDto(field.Name, field.Text));
                }
            }
            else if (field.IsChanged)
            {
                cells.Add(new CellEditDto(field.Name, field.IsNull ? null : field.Text));
            }
        }

        if (cells.Count == 0)
        {
            EditStatus = Strings.EditNothingChanged;
            EditStatusIsError = true;
            return;
        }

        var summary = string.Join(", ", cells.Select(c => c.Column + "=" + (c.Text ?? "NULL")));
        var change = kind == RowChangeKind.Insert
            ? new PendingChangeViewModel(new RowChangeDto(kind, null, cells), "#" + Guid.NewGuid().ToString("N"), Strings.Format(Strings.EditSummaryInsert, summary))
            : new PendingChangeViewModel(new RowChangeDto(kind, _editKey, cells), _editRowKey, Strings.Format(Strings.EditSummaryUpdate, _editRowKey, summary));
        AddPending(change);
        IsEditing = false;
    }

    /// <summary>Closes the form without keeping it.</summary>
    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    /// <summary>Drops every pending change.</summary>
    [RelayCommand]
    private void DiscardAll()
    {
        Pending.Clear();
        Confirmation = null;
        _awaiting = null;
        IsEditing = false;
        PendingChanged();
    }

    /// <summary>Drops one pending change.</summary>
    [RelayCommand]
    private void RemovePending(PendingChangeViewModel change)
    {
        Pending.Remove(change);
        PendingChanged();
    }

    private void AddPending(PendingChangeViewModel change)
    {
        // A later change of the same existing row replaces the earlier one; a delete wins over an update.
        foreach (var earlier in Pending.Where(p => p.RowKey == change.RowKey && !p.RowKey.StartsWith('#')).ToList())
        {
            Pending.Remove(earlier);
        }

        Pending.Add(change);
        EditStatus = null;
        PendingChanged();
    }

    private void PendingChanged()
    {
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(SaveText));
        SaveCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave() => HasPending && !IsSaving;

    /// <summary>Applies the pending changes in one transaction.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => ApplyAsync(new ApplyDataChangesRequest(
        _owner.Session.SessionId.Value, _objectId, [.. Pending.Select(p => p.Change)]));

    /// <summary>Applies the changes the user just confirmed.</summary>
    [RelayCommand]
    private Task ConfirmSaveAsync()
    {
        if (Confirmation is not { } prompt || _awaiting is not { } request)
        {
            return Task.CompletedTask;
        }

        Confirmation = null;
        _awaiting = null;
        return ApplyAsync(request with { ConfirmationToken = prompt.Token });
    }

    /// <summary>Gives up the confirmation; the changes stay pending.</summary>
    [RelayCommand]
    private void CancelSave()
    {
        Confirmation = null;
        _awaiting = null;
    }

    private async Task ApplyAsync(ApplyDataChangesRequest request)
    {
        IsSaving = true;
        SaveCommand.NotifyCanExecuteChanged();
        EditStatus = null;
        EditStatusIsError = false;
        try
        {
            var result = await _owner.RunAsync<IApplyDataChangesUseCase, Result<DataChangesResultDto>>(
                uc => uc.ExecuteAsync(request, CancellationToken.None));
            if (result.IsFailure)
            {
                EditStatusIsError = !result.IsCancelled;
                EditStatus = result.IsCancelled ? Strings.BrowseCancelled : Strings.Format(Strings.EditFailed, result.Error.Message);
                return;
            }

            var outcome = result.Value;
            if (outcome.Confirmation is { } needed)
            {
                _awaiting = request;
                Confirmation = new ConfirmationPromptViewModel(needed);
                if (!outcome.TransactionUsed)
                {
                    EditStatus = Strings.EditNoTransaction;
                }

                return;
            }

            if (outcome.Applied)
            {
                Pending.Clear();
                PendingChanged();
                EditStatus = Strings.Format(Strings.EditApplied, outcome.ChangesApplied);
                await LoadAsync();
                return;
            }

            EditStatusIsError = true;
            var message = outcome.FailedChangeIndex is { } index
                ? Strings.Format(Strings.EditFailedAt, index + 1, outcome.ErrorMessage)
                : Strings.Format(Strings.EditFailed, outcome.ErrorMessage);
            if (!outcome.TransactionUsed && outcome.ChangesApplied > 0)
            {
                // Without a transaction what ran stays: drop it from the list so that it is not applied twice.
                for (var i = 0; i < outcome.ChangesApplied && Pending.Count > 0; i++)
                {
                    Pending.RemoveAt(0);
                }

                PendingChanged();
                message += " " + Strings.EditNoTransaction;
            }

            EditStatus = message;
        }
        finally
        {
            IsSaving = false;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }
}
