using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>The footer of the grid and the value panel: refresh, edit, move between rows and result size (ADR-MDA-057).</summary>
public sealed partial class ResultGridViewModel
{
    private TableBrowserViewModel? _attached;
    private int _resultSize = TableBrowserViewModel.DefaultResultSize;

    /// <summary>The editing of the rows shown: an opened table, or a query result that reads one table.</summary>
    public TableBrowserViewModel? Editor => Browser ?? _attached;

    /// <summary>Whether rows can be added, changed and deleted.</summary>
    public bool CanEditRows => Editor is { CanEdit: true };

    /// <summary>Whether there are changes to save or discard.</summary>
    public bool HasPendingChanges => Editor is { HasPending: true };

    /// <summary>The whole value of the current cell, as copied to the clipboard; a NULL copies nothing.</summary>
    public string CopyText => SelectedRow is { } row && CurrentColumn >= 0 && CurrentColumn < row.Cells.Count
        && row.Raw?[CurrentColumn] is not null ? ValueText : string.Empty;

    /// <summary>Orders by the current column only, keeping the filters: on the server for an opened table.</summary>
    public Task SortByCurrentColumnAsync(bool descending)
    {
        var chosen = ColumnSettings.Select(s =>
        {
            var copy = s.Copy();
            copy.Order = copy.Orders[copy.Index != CurrentColumn ? 0 : descending ? 2 : 1];
            return copy;
        });
        return ApplySettingsAsync(chosen.ToList());
    }

    /// <summary>Whether the rows can be read again.</summary>
    public bool CanRefresh => Browser is not null || Rerun is not null;

    /// <summary>The command whose rows are shown, or the name of the opened table.</summary>
    public string Statement { get; internal set; } = string.Empty;

    /// <summary>Whether the header says something the tab does not: an opened table would only repeat its name.</summary>
    public bool ShowStatement => Statement != Title;

    /// <summary>Runs the statement of a query result again; <c>null</c> when it cannot.</summary>
    internal Func<int, Task<QueryResultPageDto?>>? Rerun { get; set; }

    /// <summary>Raised when the user asks to edit the current cell: the view focuses the value panel.</summary>
    public event EventHandler? ValueFocusRequested;

    /// <summary>Rows read each time.</summary>
    public string ResultSizeText
    {
        get => (Browser?.ResultSize ?? _resultSize).ToString(CultureInfo.CurrentCulture);
        set => _ = SetResultSizeAsync(value);
    }

    /// <summary>The text of the value panel, editable when the cell can be changed.</summary>
    [ObservableProperty]
    private string _valueEdit = string.Empty;

    /// <summary>Whether the value panel edits the current cell.</summary>
    public bool CanEditValue => Editor?.CanEditCell(SelectedRow?.Raw, CurrentColumn) == true;

    /// <summary>Whether the value panel only shows.</summary>
    public bool IsValueReadOnly => !CanEditValue;

    /// <summary>Whether the current cell is chosen from a list: it is a boolean that can be changed.</summary>
    public bool IsBooleanValue => CanEditValue && Editor?.IsBooleanColumn(CurrentColumn) == true;

    /// <summary>Whether the current value is typed, or only shown.</summary>
    public bool IsTextValue => !IsBooleanValue;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>The values of a boolean; NULL has its own button.</summary>
    public IReadOnlyList<string> BooleanChoices => ["true", "false"];
#pragma warning restore CA1822

    internal void AttachEditor(TableBrowserViewModel editor)
    {
        _attached = editor;
        Listen(editor);
        RaiseEditor();
    }

    private void Listen(TableBrowserViewModel editor) => editor.PropertyChanged += OnEditorChanged;

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TableBrowserViewModel.CanEdit) or nameof(TableBrowserViewModel.HasPending))
        {
            RaiseEditor();
        }
    }

    private void RaiseEditor()
    {
        OnPropertyChanged(nameof(Editor));
        OnPropertyChanged(nameof(CanEditRows));
        OnPropertyChanged(nameof(HasPendingChanges));
        RefreshValueEdit();
    }

    partial void OnSelectedRowChanged(ResultRowViewModel? value)
    {
        RefreshValueEdit();
        _map?.RaiseSelection();
    }

    partial void OnCurrentColumnChanged(int value) => RefreshValueEdit();

    private void RefreshValueEdit()
    {
        ValueEdit = CanEditValue ? TableBrowserViewModel.CellText(SelectedRow!.Raw![CurrentColumn]) : ValueText;
        OnPropertyChanged(nameof(CanEditValue));
        OnPropertyChanged(nameof(IsValueReadOnly));
        OnPropertyChanged(nameof(IsBooleanValue));
        OnPropertyChanged(nameof(IsTextValue));
        RefreshPreview();
    }

    private async Task SetResultSizeAsync(string text)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var size) || size < 1)
        {
            OnPropertyChanged(nameof(ResultSizeText));
            return;
        }

        if (Browser is { } browser)
        {
            if (size != browser.ResultSize)
            {
                await browser.SetResultSizeAsync(size);
            }
        }
        else if (size != _resultSize)
        {
            // A typed query is read at most as far as the application reads; the field shows what is used.
            _resultSize = Math.Min(size, 500);
            await RefreshAsync();
        }

        OnPropertyChanged(nameof(ResultSizeText));
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (HasPendingChanges)
        {
            return;
        }

        if (Browser is { } browser)
        {
            await browser.ReloadCommand.ExecuteAsync(null);
        }
        else if (Rerun is { } rerun && await rerun(_resultSize) is { } page)
        {
            Show(page);
        }
    }

    [RelayCommand]
    private void EditCell()
    {
        Preview.ShowForEditing();
        ValueFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ApplyValue() => Editor?.SetCell(SelectedRow?.Raw, CurrentColumn, ValueEdit);

    [RelayCommand]
    private void SetValueNull() => Editor?.SetCell(SelectedRow?.Raw, CurrentColumn, null);

    [RelayCommand]
    private void RevertValue() => RefreshValueEdit();

    // The save button of the value panel writes at once; Enter only keeps the value among the pending changes.
    [RelayCommand]
    private async Task SaveValueAsync()
    {
        ApplyValue();
        if (Editor is { HasPending: true } editor && editor.SaveCommand.CanExecute(null))
        {
            await editor.SaveCommand.ExecuteAsync(null);
        }
    }

    private int SelectedIndex()
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (ReferenceEquals(Rows[i], SelectedRow))
            {
                return i;
            }
        }

        return -1;
    }

    private void Select(int index) => SelectedRow = index >= 0 && index < Rows.Count ? Rows[index] : SelectedRow;

    [RelayCommand]
    private async Task FirstRowAsync()
    {
        if (Browser is { HasPreviousPage: true } browser)
        {
            await browser.FirstPageAsync();
        }

        Select(0);
    }

    [RelayCommand]
    private async Task PreviousRowAsync()
    {
        var index = SelectedIndex();
        if (index > 0)
        {
            Select(index - 1);
        }
        else if (Browser is { HasPreviousPage: true } browser && browser.PreviousCommand.CanExecute(null))
        {
            await browser.PreviousCommand.ExecuteAsync(null);
            Select(Rows.Count - 1);
        }
        else
        {
            Select(0);
        }
    }

    [RelayCommand]
    private async Task NextRowAsync()
    {
        var index = SelectedIndex();
        if (index + 1 < Rows.Count)
        {
            Select(index + 1);
        }
        else if (Browser is { HasNextPage: true } browser && browser.NextCommand.CanExecute(null))
        {
            await browser.NextCommand.ExecuteAsync(null);
            Select(0);
        }
    }

    [RelayCommand]
    private void LastRow() => Select(Rows.Count - 1);
}
