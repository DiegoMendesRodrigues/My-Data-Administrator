using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Preview;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>One cell of the row being edited.</summary>
public sealed partial class FieldEditViewModel : ViewModelBase
{
    internal FieldEditViewModel(string name, string typeText, bool editable, string originalText, bool originalIsNull)
    {
        Name = name;
        TypeText = typeText;
        IsEditable = editable;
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
    internal PendingChangeViewModel(RowChangeDto change, string rowKey, string summary, IReadOnlyList<object?>? raw = null)
    {
        Raw = raw;
        Change = change;
        RowKey = rowKey;
        Summary = summary;
    }

    /// <summary>The row as it was read, for a change to an existing one.</summary>
    internal IReadOnlyList<object?>? Raw { get; }

    /// <summary>Whether the typed values can be opened again in the form (a deletion has none).</summary>
    public bool CanReopen => Change.Kind != RowChangeKind.Delete;

    /// <summary>Label.</summary>
    public string EditText => Strings.EditEditRow;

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
    private PendingChangeViewModel? _reopened;
    private RowChangeKind? _editKind;
    private IReadOnlyList<object?>? _editRaw;
    private IReadOnlyList<object?>? _editKey;
    private string _editRowKey = string.Empty;

    /// <summary>Import of a file into this table.</summary>
    public ImportViewModel Import { get; }

    /// <summary>Whether a file can be imported into this table (a table, on a connection that is not read-only).</summary>
    public bool CanImport => _isTable && !_attached && !_owner.Profile.ReadOnly;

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

    /// <summary>What the progress bar says while <see cref="IsSaving"/>.</summary>
    [ObservableProperty]
    private string _savingText = string.Empty;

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
    public string SaveText => Strings.Format(Strings.EditSave, Pending.Count);

    /// <summary>Label.</summary>
    public string ApplyEditText => Strings.EditSaveNow;

    /// <summary>Label.</summary>
    public string CancelEditText => Strings.EditCancel;

    /// <summary>Label.</summary>
    public string PendingTitle => Strings.EditPendingTitle;

    /// <summary>Hint about the text formats.</summary>
    public string FieldHint => Strings.EditFieldHint;

    private ResultGridViewModel SelectedGrid => Grid;

    private Task RefuseWhilePendingAsync()
    {
        EditStatus = Strings.EditSaveOrDiscard;
        EditStatusIsError = true;
        return Task.CompletedTask;
    }

    private void UpdateEditability()
    {
        var hasKey = _attached ? _keyOrder.Count > 0 : _columns?.Any(c => c.IsPrimaryKey) == true;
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
        DateTime { Kind: DateTimeKind.Unspecified } dt => dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static bool IsEditableKind(BrowseValueKind kind) => kind != BrowseValueKind.Other;

    /// <summary>A binary value is edited as hexadecimal text, up to 8 KiB; bigger ones stay read-only.</summary>
    // A spatial value or column is read only (ADR-MDA-079).
    private static bool IsEditableValue(BrowseColumnDto column, object? value) =>
        IsEditableKind(column.Kind) && value is not SpatialValue && value is not TruncatedText && !SpatialTypes.IsSpatial(column.DataType)
        && (column.Kind != BrowseValueKind.Binary || value is not byte[] { Length: > 8 * 1024 });

    private IReadOnlyList<object?>? KeyOf(IReadOnlyList<object?> raw)
    {
        if (_columns is null)
        {
            return null;
        }

        if (_attached)
        {
            // The use case reads the key in the order of the table, not of the result.
            return [.. _keyOrder.Select(i => raw[i])];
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
            if (_unmapped.Contains(i))
            {
                continue;
            }

            var column = _columns[i];
            var value = raw?[i];
            var editable = IsEditableValue(column, value);
            var note = column.IsPrimaryKey && kind == RowChangeKind.Update && editable
                ? Strings.EditKeyWarning
                : IsEditableValue(column, value)
                    ? (column.Kind == BrowseValueKind.Binary ? (column.DataType ?? string.Empty) + " · " + Strings.EditBinaryHint : column.DataType ?? string.Empty)
                    : Strings.EditNotEditable;
            Fields.Add(new FieldEditViewModel(
                column.Name, note, editable, EditText(value), raw is not null && value is null));
        }

        _reopened = null;
        _editKind = kind;
        _editRaw = raw;
        _editKey = raw is null || kind == RowChangeKind.Insert ? null : KeyOf(raw);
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

    /// <summary>Opens a new row filled with the selected one; the key is left for the database or the user to fill.</summary>
    [RelayCommand]
    private void DuplicateSelected()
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

        OpenForm(Strings.EditNewRow, RowChangeKind.Insert, raw);
        var keys = _columns.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var field in Fields.Where(f => keys.Contains(f.Name)))
        {
            field.Text = string.Empty;
            field.IsNull = false;
        }
    }

    /// <summary>Whether the cell of <paramref name="column"/> in <paramref name="raw"/> can be changed.</summary>
    internal bool CanEditCell(IReadOnlyList<object?>? raw, int column) =>
        CanEdit && _columns is not null && raw is not null && column >= 0 && column < _columns.Count && !_unmapped.Contains(column)
        && IsEditableValue(_columns[column], raw[column]);

    internal bool IsBooleanColumn(int column) => _columns is not null && column >= 0 && column < _columns.Count && _columns[column].Kind == BrowseValueKind.Boolean;

    private static string SaveError(string? code, string? message) =>
        code == "edit.value_invalid" && message?.Split('\'') is [_, var column, ..]
            ? Strings.Format(Strings.EditValueInvalid, column)
            : ErrorTexts.Describe(code, message);

    /// <summary>The text that edits the value of a cell, as the save reads it back.</summary>
    internal static string CellText(object? value) => EditText(value);

    /// <summary>Puts the new value of one cell in the pending changes; <c>null</c> is NULL.</summary>
    internal bool SetCell(IReadOnlyList<object?>? raw, int column, string? text)
    {
        if (!CanEditCell(raw, column))
        {
            return false;
        }

        var value = raw![column];
        var same = text is null ? value is null : value is not null && text == EditText(value);
        var key = KeyOf(raw)!;
        var rowKey = KeyText(key);
        var earlier = Pending.FirstOrDefault(p => p.RowKey == rowKey && p.Change.Kind == RowChangeKind.Update);
        if (same && earlier?.Change.Values.Any(c => c.Column == _columns![column].Name) != true)
        {
            return false;
        }

        AddCell(raw!, new CellEditDto(_columns![column].Name, text));
        return true;
    }

    private void AddCell(IReadOnlyList<object?> raw, CellEditDto cell)
    {
        var key = KeyOf(raw)!;
        var rowKey = KeyText(key);
        var earlier = Pending.FirstOrDefault(p => p.RowKey == rowKey && p.Change.Kind == RowChangeKind.Update);
        List<CellEditDto> cells = [.. earlier?.Change.Values.Where(c => c.Column != cell.Column) ?? [], cell];
        var summary = string.Join(", ", cells.Select(c => c.Column + "=" + CellSummary(c)));
        AddPending(new PendingChangeViewModel(
            new RowChangeDto(RowChangeKind.Update, key, cells), rowKey, Strings.Format(Strings.EditSummaryUpdate, rowKey, summary), raw));
    }

    private static string CellSummary(CellEditDto cell) =>
        cell.Bytes is { } bytes ? ValuePreviewViewModel.SizeText(bytes.Length)
            : cell.Text is { Length: > 200 } text ? text[..200] + "…" : cell.Text ?? "NULL";

    // A binary value may be replaced by a file whatever its size is, unlike the text of its hexadecimal form.
    internal bool CanReplaceBytes(IReadOnlyList<object?>? raw, int column) =>
        CanEdit && _columns is not null && raw is not null && column >= 0 && column < _columns.Count && !_unmapped.Contains(column)
        && _columns[column].Kind == BrowseValueKind.Binary && !SpatialTypes.IsSpatial(_columns[column].DataType) && raw[column] is not SpatialValue;

    internal void SetCellBytes(IReadOnlyList<object?> raw, int column, byte[] bytes) =>
        AddCell(raw, new CellEditDto(_columns![column].Name, null) { Bytes = bytes });

    // The whole value takes the place of its beginning in the row, which may then be edited.
    internal async Task LoadValueAsync(IReadOnlyList<object?> raw, int column)
    {
        if (_columns is null || raw is not IList<object?> row || KeyOf(raw) is not { } key || IsSaving)
        {
            return;
        }

        SavingText = Strings.ProgressReadingValue;
        IsSaving = true;
        try
        {
            var session = _owner.Session.SessionId.Value;
            var objectId = _objectId;
            var name = _columns[column].Name;
            var read = await _owner.RunAsync<IReadCellValueUseCase, Result<object?>>(
                uc => uc.ExecuteAsync(session, objectId, name, key, CancellationToken.None));
            if (read.IsFailure)
            {
                EditStatusIsError = !read.IsCancelled;
                EditStatus = read.IsCancelled ? Strings.BrowseCancelled : ErrorTexts.Describe(read.Error!.Code, read.Error.Message);
                return;
            }

            row[column] = read.Value;
        }
        finally
        {
            IsSaving = false;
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

    /// <summary>Label.</summary>
    public string PasteText => Strings.EditPaste;

    /// <summary>
    /// Pastes tab-separated text (as copied from a spreadsheet) from the selected row and <paramref name="startColumn"/>
    /// (the first column that is not a key when null). One pending change per row; the whole paste is refused when
    /// any piece falls outside the page or on a column that cannot be edited, so nothing is half applied.
    /// </summary>
    /// <returns>How many rows were put in the pending list; 0 when nothing changed or it was refused.</returns>
    public int PasteCells(string text, int? startColumn)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!CanEdit || _columns is null)
        {
            return 0;
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        if (lines.Length == 0 || (lines.Length == 1 && lines[0].Length == 0))
        {
            return 0;
        }

        var first = SelectedGrid.SelectedRow is { } selected ? SelectedGrid.Rows.ToList().IndexOf(selected) : -1;
        if (first < 0)
        {
            return RefusePaste(Strings.EditPasteNeedsRow);
        }

        if (first + lines.Length > SelectedGrid.Rows.Count)
        {
            return RefusePaste(Strings.EditPasteTooManyRows);
        }

        var firstColumn = startColumn ?? _columns.ToList().FindIndex(c => !c.IsPrimaryKey);
        if (firstColumn < 0)
        {
            return RefusePaste(Strings.EditPasteTooManyColumns);
        }

        var changes = new List<PendingChangeViewModel>();
        for (var r = 0; r < lines.Length; r++)
        {
            var raw = SelectedGrid.Rows[first + r].Raw;
            if (raw is null)
            {
                return RefusePaste(Strings.EditPasteNeedsRow);
            }

            var pieces = lines[r].Split('\t');
            if (firstColumn + pieces.Length > _columns.Count)
            {
                return RefusePaste(Strings.EditPasteTooManyColumns);
            }

            var cells = new List<CellEditDto>();
            for (var c = 0; c < pieces.Length; c++)
            {
                var column = _columns[firstColumn + c];
                var value = raw[firstColumn + c];
                if (column.IsPrimaryKey || !IsEditableValue(column, value))
                {
                    return RefusePaste(Strings.Format(Strings.EditPasteNotEditable, column.Name));
                }

                // An empty piece is NULL, except in a text column where it is the empty text.
                var piece = pieces[c];
                string? newText = piece.Length == 0 && column.Kind != BrowseValueKind.Text ? null : piece;
                var same = newText is null ? value is null : value is not null && newText == EditText(value);
                if (!same)
                {
                    cells.Add(new CellEditDto(column.Name, newText));
                }
            }

            if (cells.Count > 0)
            {
                var key = KeyOf(raw)!;
                var summary = string.Join(", ", cells.Select(c => c.Column + "=" + CellSummary(c)));
                changes.Add(new PendingChangeViewModel(
                    new RowChangeDto(RowChangeKind.Update, key, cells), KeyText(key), Strings.Format(Strings.EditSummaryUpdate, KeyText(key), summary), raw));
            }
        }

        foreach (var change in changes)
        {
            AddPending(change);
        }

        EditStatusIsError = false;
        EditStatus = Strings.Format(Strings.EditPasted, changes.Count);
        return changes.Count;
    }

    // What was read goes with the change, so that a write by someone else is found instead of overwritten.
    private RowChangeDto WithOriginals(PendingChangeViewModel pending)
    {
        if (pending.Change.Kind != RowChangeKind.Update || pending.Raw is not { } raw || _columns is null)
        {
            return pending.Change;
        }

        var originals = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var i = 0; i < _columns.Count && i < raw.Count; i++)
        {
            if (!_unmapped.Contains(i) && pending.Change.Values.Any(c => c.Column == _columns[i].Name))
            {
                originals[_columns[i].Name] = raw[i];
            }
        }

        return pending.Change with { Originals = originals };
    }

    private int RefusePaste(string message)
    {
        EditStatusIsError = true;
        EditStatus = message;
        return 0;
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

        var reopened = _reopened is not null && Pending.Contains(_reopened) ? _reopened : null;
        if (cells.Count == 0)
        {
            if (reopened is not null && kind == RowChangeKind.Update)
            {
                // Every field went back to what was read: there is no change left.
                Pending.Remove(reopened);
                PendingChanged();
                IsEditing = false;
                return;
            }

            EditStatus = Strings.EditNothingChanged;
            EditStatusIsError = true;
            return;
        }

        var summary = string.Join(", ", cells.Select(c => c.Column + "=" + CellSummary(c)));
        var change = kind == RowChangeKind.Insert
            ? new PendingChangeViewModel(new RowChangeDto(kind, null, cells), "#" + Guid.NewGuid().ToString("N"), Strings.Format(Strings.EditSummaryInsert, summary))
            : new PendingChangeViewModel(new RowChangeDto(kind, _editKey, cells), _editRowKey, Strings.Format(Strings.EditSummaryUpdate, _editRowKey, summary), _editRaw);
        if (reopened is null)
        {
            AddPending(change);
        }
        else
        {
            Pending[Pending.IndexOf(reopened)] = change;
            EditStatus = null;
            PendingChanged();
        }

        _reopened = null;
        IsEditing = false;
    }

    /// <summary>Keeps the form and saves at once, with anything else still pending (production still asks first).</summary>
    [RelayCommand]
    private Task SaveEditAsync()
    {
        ApplyEdit();
        return IsEditing || !CanSave() ? Task.CompletedTask : SaveAsync();
    }

    /// <summary>
    /// Deletes the selected row right away. The view has already asked the user, so the confirmation of the Security Engine is
    /// answered with its own token; other pending changes stay pending.
    /// </summary>
    [RelayCommand]
    private async Task DeleteSelectedNowAsync()
    {
        if (!CanEdit || _columns is null || IsSaving)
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
        var rowKey = KeyText(key);
        var request = new ApplyDataChangesRequest(
            _owner.Session.SessionId.Value, _objectId, [new RowChangeDto(RowChangeKind.Delete, key, [])]);
        SavingText = Strings.ProgressDeleting;
        IsSaving = true;
        SaveCommand.NotifyCanExecuteChanged();
        EditStatus = null;
        EditStatusIsError = false;
        try
        {
            var result = await _owner.RunAsync<IApplyDataChangesUseCase, Result<DataChangesResultDto>>(
                uc => uc.ExecuteAsync(request, CancellationToken.None));
            if (result is { IsSuccess: true, Value.Confirmation: { } needed })
            {
                var confirmed = request with { ConfirmationToken = needed.Token };
                result = await _owner.RunAsync<IApplyDataChangesUseCase, Result<DataChangesResultDto>>(
                    uc => uc.ExecuteAsync(confirmed, CancellationToken.None));
            }

            if (result.IsSuccess && result.Value.Applied)
            {
                foreach (var stale in Pending.Where(p => p.RowKey == rowKey).ToList())
                {
                    Pending.Remove(stale);
                }

                PendingChanged();
                EditStatus = Strings.Format(Strings.EditApplied, result.Value.ChangesApplied);
                UserNotices.Post(false, EditStatus);
                await ReloadDataAsync();
                return;
            }

            EditStatusIsError = !result.IsCancelled;
            EditStatus = result.IsCancelled
                ? Strings.BrowseCancelled
                : Strings.Format(Strings.EditFailed, result.IsFailure ? SaveError(result.Error.Code, result.Error.Message) : Messages.Translate(result.Value.ErrorMessage));
            UserNotices.Post(EditStatusIsError, EditStatus);
        }
        finally
        {
            IsSaving = false;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Puts the values of a pending change back in the form, to be corrected without typing them again.</summary>
    [RelayCommand]
    private void ReopenPending(PendingChangeViewModel change)
    {
        if (!change.CanReopen || _columns is null || !Pending.Contains(change))
        {
            return;
        }

        var insert = change.Change.Kind == RowChangeKind.Insert;
        if (!insert && change.Raw is null)
        {
            return;
        }

        OpenForm(insert ? Strings.EditNewRow : change.Summary, change.Change.Kind, insert ? null : change.Raw);
        foreach (var cell in change.Change.Values)
        {
            if (Fields.FirstOrDefault(f => f.Name == cell.Column) is { } field)
            {
                field.Text = cell.Text ?? string.Empty;
                field.IsNull = cell.Text is null;
            }
        }

        _reopened = change;
    }

    // After a failed save the change that was refused comes back in the form, with what was typed.
    private void ReopenFailed(int? index, string? errorMessage)
    {
        var column = errorMessage?.Split('\'') is [_, var named, ..] ? named : null;
        var failed = index is { } i && i >= 0 && i < Pending.Count
            ? Pending[i]
            : Pending.FirstOrDefault(p => p.Change.Values.Any(c => c.Column == column))
                ?? (Pending.Count == 1 ? Pending[0] : null);
        if (failed is not null)
        {
            ReopenPending(failed);
        }
    }

    /// <summary>Closes the form without keeping it.</summary>
    [RelayCommand]
    private void CancelEdit()
    {
        _reopened = null;
        IsEditing = false;
    }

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
    private Task SaveAsync()
    {
        // A pending change open for correction is saved as it is in the form.
        if (IsEditing && _reopened is not null)
        {
            ApplyEdit();
            if (IsEditing || !HasPending)
            {
                return Task.CompletedTask;
            }
        }

        return ApplyAsync(new ApplyDataChangesRequest(
            _owner.Session.SessionId.Value, _objectId, [.. Pending.Select(WithOriginals)]));
    }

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
        SavingText = Strings.ProgressSaving;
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
                if (!result.IsCancelled)
                {
                    ReopenFailed(null, result.Error.Message);
                }

                EditStatusIsError = !result.IsCancelled;
                EditStatus = result.IsCancelled ? Strings.BrowseCancelled : Strings.Format(Strings.EditFailed, SaveError(result.Error.Code, result.Error.Message));
                UserNotices.Post(EditStatusIsError, EditStatus);
                return;
            }

            var outcome = result.Value;
            if (outcome.Confirmation is { } needed)
            {
                _awaiting = request;
                var keys = _columns?.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToHashSet(StringComparer.Ordinal) ?? [];
                var changesKey = request.Changes.Any(c => c.Kind == RowChangeKind.Update && c.Values.Any(v => keys.Contains(v.Column)));
                Confirmation = new ConfirmationPromptViewModel(needed, question: changesKey ? Strings.ConfirmKeyChange : null);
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
                UserNotices.Post(false, EditStatus);
                await ReloadDataAsync();
                return;
            }

            var refused = outcome.FailedChangeIndex is { } at && at >= 0 && at < Pending.Count ? Pending[at] : null;
            var message = outcome.FailedChangeIndex is { } index
                ? Strings.Format(Strings.EditFailedAt, index + 1, Messages.Translate(outcome.ErrorMessage))
                : Strings.Format(Strings.EditFailed, Messages.Translate(outcome.ErrorMessage));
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

            ReopenFailed(refused is null ? null : Pending.IndexOf(refused), outcome.ErrorMessage);
            EditStatusIsError = true;
            EditStatus = message;
            UserNotices.Post(true, EditStatus);
        }
        finally
        {
            IsSaving = false;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }
}
