using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.TableDesigner;

/// <summary>
/// The "new table" screen (RF-MDA-012 to 014, ADR-MDA-060): header, the tabs of the parts of a table and a footer. Saving shows
/// the DDL and asks for confirmation.
/// </summary>
public sealed partial class TableDesignerViewModel : PageViewModel
{
    /// <summary>Position of the columns tab.</summary>
    public const int ColumnsTab = 0;

    /// <summary>Position of the DDL tab.</summary>
    public const int DdlTab = 6;

    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _workspaces;
    private readonly MetadataNodeViewModel _schema;
    private string? _token;

    /// <summary>Creates the screen for a new table of <paramref name="schema"/>.</summary>
    internal TableDesignerViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces, SessionWorkspaceViewModel workspace, MetadataNodeViewModel schema)
    {
        _useCases = useCases;
        _workspaces = workspaces;
        _schema = schema;
        Workspace = workspace;
        WasUsed = true; // Opening another page must not throw the drawing away.
    }

    /// <summary>The session the table is created in.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <inheritdoc />
    public override string Title => TableName.Trim().Length == 0 ? Strings.DesignerTitle : TableName.Trim();

    /// <inheritdoc />
    public override string? IconConnectorId => Workspace.IconConnectorId;

    /// <summary>Columns.</summary>
    public ObservableCollection<DesignColumn> Columns { get; } = [];

    /// <summary>Unique keys and checks.</summary>
    public ObservableCollection<DesignKey> Keys { get; } = [];

    /// <summary>Foreign keys.</summary>
    public ObservableCollection<DesignForeignKey> ForeignKeys { get; } = [];

    /// <summary>Indexes.</summary>
    public ObservableCollection<DesignIndex> Indexes { get; } = [];

    /// <summary>Virtual columns.</summary>
    public ObservableCollection<DesignVirtual> VirtualColumns { get; } = [];

    /// <summary>Virtual unique keys.</summary>
    public ObservableCollection<DesignVirtual> VirtualKeys { get; } = [];

    /// <summary>Virtual foreign keys.</summary>
    public ObservableCollection<DesignVirtual> VirtualForeignKeys { get; } = [];

    /// <summary>Virtual references.</summary>
    public ObservableCollection<DesignVirtual> VirtualReferences { get; } = [];

    /// <summary>Name of the table.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _tableName = "NewTable";

    /// <summary>Description of the table.</summary>
    [ObservableProperty]
    private string _comment = string.Empty;

    /// <summary>Strict typing (SQLite).</summary>
    [ObservableProperty]
    private bool _strict;

    /// <summary>What the database offers; <c>null</c> while unknown or when it cannot create tables here.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Types), nameof(HasComment), nameof(HasColumnComment), nameof(HasIdentity), nameof(HasForeignKeys), nameof(HasIndexes), nameof(HasStrict))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private TableDesignerProfile? _profile;

    /// <summary>The selected tab.</summary>
    [ObservableProperty]
    private int _selectedTab;

    /// <summary>The selected column.</summary>
    [ObservableProperty]
    private DesignColumn? _selectedColumn;

    /// <summary>The selected key.</summary>
    [ObservableProperty]
    private DesignKey? _selectedKey;

    /// <summary>The selected foreign key.</summary>
    [ObservableProperty]
    private DesignForeignKey? _selectedForeignKey;

    /// <summary>The selected index.</summary>
    [ObservableProperty]
    private DesignIndex? _selectedIndex;

    /// <summary>The DDL of what is drawn.</summary>
    [ObservableProperty]
    private string _ddl = string.Empty;

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether a confirmation waits.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>Whether something is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isBusy;

    /// <summary>Whether the table was created; the drawing can no longer be saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isCreated;

    /// <summary>Type names to choose from.</summary>
    public IReadOnlyList<string> Types => Profile?.Types ?? [];

    /// <summary>Whether a table has a description.</summary>
    public bool HasComment => Profile?.TableComment == true;

    /// <summary>Whether a column has a description.</summary>
    public bool HasColumnComment => Profile?.ColumnComment == true;

    /// <summary>Whether there is automatic increment.</summary>
    public bool HasIdentity => Profile?.Identity == true;

    /// <summary>Whether there are foreign keys.</summary>
    public bool HasForeignKeys => Profile?.ForeignKeys == true;

    /// <summary>Whether there are indexes.</summary>
    public bool HasIndexes => Profile?.Indexes == true;

    /// <summary>Whether there is strict typing.</summary>
    public bool HasStrict => Profile?.Strict == true;

    /// <summary>Task of the last load, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => Loading = Profile is null ? LoadAsync() : Task.CompletedTask;

    private async Task LoadAsync()
    {
        var session = Workspace.Session.SessionId.Value;
        var profile = await _useCases.RunAsync<ITableDesignUseCases, Result<TableDesignerProfile?>>(u => u.DescribeAsync(session, CancellationToken.None));
        if (profile.IsFailure)
        {
            Status = profile.Error!.Message;
            return;
        }

        Profile = profile.Value;
        Status = Profile is null ? Strings.DesignerUnavailable : Workspace.IsReadOnly ? Strings.DesignerReadOnly : null;
    }

    /// <summary>A column to edit in the window: a copy of the selected one, or a new one.</summary>
    public DesignColumn DraftColumn(bool isNew) => !isNew && SelectedColumn is { } column
        ? column.Copy()
        : new DesignColumn { Name = $"Column{Columns.Count + 1}", Type = Types.Count > 0 ? Types[0] : string.Empty };

    /// <summary>Keeps what the column window returned.</summary>
    public void ApplyColumn(DesignColumn draft, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var index = isNew || SelectedColumn is null ? -1 : Columns.IndexOf(SelectedColumn);
        if (index < 0)
        {
            Columns.Add(draft);
        }
        else
        {
            Columns[index] = draft;
        }

        SelectedColumn = draft;
        Renumber();
    }

    /// <summary>Adds an empty line to the list of the selected tab; columns go through their window.</summary>
    public void AddItem()
    {
        switch (SelectedTab)
        {
            case 1:
                Keys.Add(SelectedKey = new DesignKey());
                break;
            case 2 when HasForeignKeys:
                ForeignKeys.Add(SelectedForeignKey = new DesignForeignKey());
                break;
            case 3 when HasIndexes:
                Indexes.Add(SelectedIndex = new DesignIndex { Name = $"ix_{TableName.Trim()}_{Indexes.Count + 1}" });
                break;
        }
    }

    [RelayCommand]
    private void Remove()
    {
        switch (SelectedTab)
        {
            case ColumnsTab when SelectedColumn is { } column:
                Columns.Remove(column);
                Renumber();
                break;
            case 1 when SelectedKey is { } key:
                Keys.Remove(key);
                break;
            case 2 when SelectedForeignKey is { } foreignKey:
                ForeignKeys.Remove(foreignKey);
                break;
            case 3 when SelectedIndex is { } index:
                Indexes.Remove(index);
                break;
        }
    }

    [RelayCommand]
    private void AddVirtual(ObservableCollection<DesignVirtual> list) => list.Add(new DesignVirtual());

    [RelayCommand]
    private void RemoveVirtual(ObservableCollection<DesignVirtual> list)
    {
        if (list.Count > 0)
        {
            list.RemoveAt(list.Count - 1);
        }
    }

    /// <summary>Throws the drawing away.</summary>
    [RelayCommand]
    private void Revert()
    {
        TableName = "NewTable";
        Comment = string.Empty;
        Strict = false;
        foreach (var list in new System.Collections.IList[] { Columns, Keys, ForeignKeys, Indexes, VirtualColumns, VirtualKeys, VirtualForeignKeys, VirtualReferences })
        {
            list.Clear();
        }

        Ddl = string.Empty;
        CancelConfirmation();
        Status = null;
    }

    /// <summary>Writes the DDL again from what is drawn.</summary>
    [RelayCommand]
    private async Task RefreshDdlAsync()
    {
        CancelConfirmation();
        await PreviewAsync();
    }

    private bool CanSave() => Profile is not null && !Workspace.IsReadOnly && !IsBusy && !IsCreated && TableName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var preview = await PreviewAsync();
        if (preview?.Confirmation is { } confirmation)
        {
            _token = confirmation.Token;
            IsConfirming = true;
            Status = null;
        }
    }

    [RelayCommand]
    private void CancelConfirmation()
    {
        _token = null;
        IsConfirming = false;
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_token is not { } token || IsBusy)
        {
            return;
        }

        var request = Request(token);
        CancelConfirmation();
        IsBusy = true;
        var result = await _useCases.RunAsync<ITableDesignUseCases, Result<SyncResultDto>>(u => u.ExecuteAsync(request, CancellationToken.None));
        IsBusy = false;
        if (result.IsFailure)
        {
            Status = result.IsCancelled ? Strings.BackupCancel : ErrorTexts.Describe(result.Error!.Code, result.Error.Message);
            return;
        }

        var outcome = result.Value;
        if (outcome.Status == SyncStatus.Applied)
        {
            IsCreated = true;
            Status = Strings.Format(Strings.DesignerCreated, request.Design.Table.Name);
            await _schema.ReloadChildrenAsync();
        }
        else
        {
            Status = outcome.Status == SyncStatus.PartiallyApplied
                ? Strings.Format(Strings.DesignerPartial, outcome.StepsApplied, outcome.StepsTotal, outcome.Message)
                : outcome.Message;
            if (outcome.StepsApplied > 0)
            {
                await _schema.ReloadChildrenAsync();
            }
        }
    }

    /// <summary>Opens a model of a trigger in the SQL editor, from where it runs like any other command.</summary>
    [RelayCommand]
    private void OpenTriggerModel()
    {
        Workspace.OpenInNewTab($"CREATE TRIGGER {TableName.Trim()}_trigger\nAFTER INSERT ON {TableName.Trim()}\nBEGIN\n    -- comandos\nEND;\n");
        _workspaces.Activate(Workspace);
    }

    partial void OnSelectedTabChanged(int value)
    {
        if (value == DdlTab)
        {
            Loading = PreviewAsync();
        }
    }

    private async Task<SyncPreviewDto?> PreviewAsync()
    {
        if (Profile is null)
        {
            return null;
        }

        var request = Request(null);
        var preview = await _useCases.RunAsync<ITableDesignUseCases, Result<SyncPreviewDto>>(u => u.PreviewAsync(request, CancellationToken.None));
        if (preview.IsFailure)
        {
            Ddl = string.Empty;
            Status = ErrorTexts.Describe(preview.Error!.Code, preview.Error.Message);
            return null;
        }

        var script = preview.Value.Plan.Script;
        Ddl = string.Join("\n\n", script.Statements.Select(s => s.Text + ";"));
        Status = script.Notes.Count > 0 ? string.Join('\n', script.Notes.Select(n => n.Message)) : null;
        return preview.Value;
    }

    private CreateTableRequest Request(string? token)
    {
        static string[] Split(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static string? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        var schema = _schema.Object.Name;
        var columns = Columns.Select(c => new SchemaColumn(
            c.Name.Trim(), c.FullType, null, null, null, null, !c.NotNull, Optional(c.DefaultValue), c.AutoIncrement && HasIdentity)).ToList();
        var primary = Columns.Where(c => c.PrimaryKey).Select(c => c.Name.Trim()).ToList();
        var uniques = Columns.Where(c => c.Unique).Select(c => new SchemaKey(null, [c.Name.Trim()]))
            .Concat(Keys.Where(k => k.Kind == "UNIQUE").Select(k => new SchemaKey(Optional(k.Name), Split(k.Columns)))).ToList();
        var foreignKeys = ForeignKeys.Select(f => new SchemaForeignKey(
            Optional(f.Name), Split(f.Columns), schema, f.ReferencedTable.Trim(), Split(f.ReferencedColumns), f.OnDelete, f.OnUpdate)).ToList();
        var indexes = Indexes.Select(i => new SchemaIndex(i.Name.Trim(), Split(i.Columns), i.Unique)).ToList();
        var checks = Keys.Where(k => k.Kind == "CHECK").Select(k => new SchemaCheck(Optional(k.Name), k.Columns.Trim())).ToList();
        var table = new SchemaTable(
            schema, TableName.Trim(), columns, primary.Count > 0 ? new SchemaKey(null, primary) : null, uniques, foreignKeys, indexes, checks);
        var comments = Columns.Where(c => !string.IsNullOrWhiteSpace(c.Comment)).GroupBy(c => c.Name.Trim()).ToDictionary(g => g.Key, g => g.First().Comment);
        return new CreateTableRequest(Workspace.Session.SessionId.Value, new DesignTableChange(table, Optional(Comment), comments, Strict && HasStrict), token);
    }

    private void Renumber()
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            Columns[i].Position = i + 1;
        }
    }
}
