using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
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
    private readonly MetadataNodeViewModel? _schema;
    private string? _token;
    private int _ddlVersion;
    private IReadOnlyList<SchemaTable> _tables = [];
    private static readonly string[] StrictTypes = ["INTEGER", "INT", "REAL", "TEXT", "BLOB", "ANY"];

    /// <summary>Creates the screen for a new table of <paramref name="schema"/>.</summary>
    internal TableDesignerViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces, SessionWorkspaceViewModel workspace, MetadataNodeViewModel? schema)
    {
        _useCases = useCases;
        _workspaces = workspaces;
        _schema = schema;
        Workspace = workspace;
        WasUsed = true; // Opening another page must not throw the drawing away.
        Columns.CollectionChanged += OnListChanged;
        Keys.CollectionChanged += OnListChanged;
        ForeignKeys.CollectionChanged += OnListChanged;
        Indexes.CollectionChanged += OnListChanged;
        VirtualReferences.CollectionChanged += OnListChanged;
    }

    private SchemaTable? _existing;
    private readonly MetadataNodeViewModel? _existingNode;

    /// <summary>Creates the screen that edits the table of <paramref name="node"/> (ADR-MDA-062); it is read when the page opens.</summary>
    internal TableDesignerViewModel(
        IUseCaseRunner useCases, WorkspaceHost workspaces, SessionWorkspaceViewModel workspace, MetadataNodeViewModel? schema, MetadataNodeViewModel node)
        : this(useCases, workspaces, workspace, schema)
    {
        _existingNode = node;
        _tableName = node.Object.Name;
    }

    /// <summary>Whether a new table is being drawn, not parts of one that exists.</summary>
    public bool IsNewTable => _existingNode is null;

    /// <summary>The session the table is created in.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <inheritdoc />
    public override string Title => _existingNode is not null ? Strings.Format(Strings.DesignerAlterTitle, _existingNode.Object.Name)
        : TableName.Trim().Length == 0 ? Strings.DesignerTitle : TableName.Trim();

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
    [NotifyPropertyChangedFor(nameof(Types))]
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
    [NotifyPropertyChangedFor(nameof(IsWorking))]
    private bool _isBusy;

    /// <summary>Whether the structure is still being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorking))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isLoading;

    /// <summary>Whether the progress bar shows.</summary>
    public bool IsWorking => IsLoading || IsBusy;

    /// <summary>Whether the table was created; the drawing can no longer be saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isCreated;

    /// <summary>Type names to choose from.</summary>
    public IReadOnlyList<string> Types => Strict && HasStrict ? StrictTypes
        : _existing is null ? Profile?.Types ?? []
        : [.. (Profile?.Types ?? []).Union(_existing.Columns.Select(c => SplitType(c.NativeType).Type), StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether a table has a description.</summary>
    public bool HasComment => IsNewTable && Profile?.TableComment == true;

    /// <summary>Whether a column has a description.</summary>
    public bool HasColumnComment => IsNewTable && Profile?.ColumnComment == true;

    /// <summary>Whether there is automatic increment.</summary>
    public bool HasIdentity => Profile?.Identity == true;

    /// <summary>Whether there are foreign keys.</summary>
    public bool HasForeignKeys => Profile?.ForeignKeys == true;

    /// <summary>Whether there are indexes.</summary>
    public bool HasIndexes => Profile?.Indexes == true;

    /// <summary>Whether there is strict typing.</summary>
    public bool HasStrict => IsNewTable && Profile?.Strict == true;

    /// <summary>Task of the last load, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => Loading = Profile is null ? LoadShowingProgressAsync() : Task.CompletedTask;

    private async Task LoadShowingProgressAsync()
    {
        IsLoading = true;
        try
        {
            await LoadAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadAsync()
    {
        var session = Workspace.Session.SessionId.Value;
        var profile = await _useCases.RunAsync<ITableDesignUseCases, Result<TableDesignerProfile?>>(u => u.DescribeAsync(session, CancellationToken.None));
        if (profile.IsFailure)
        {
            Status = Messages.Translate(profile.Error!.Message);
            return;
        }

        Profile = profile.Value;
        Status = Profile is null ? Strings.DesignerUnavailable : Workspace.IsReadOnly ? Strings.DesignerReadOnly : null;
        if (Profile is null)
        {
            return;
        }

        if (_existingNode is not null)
        {
            _existing = await Workspace.ReadTableAsync(_existingNode);
            if (_existing is null)
            {
                Status = Workspace.ActiveTab.Status;
                UserNotices.Remember(true, Status);
                return;
            }

            OnPropertyChanged(nameof(Types));
        }

        // The other tables of the schema, to choose the target of a foreign key.
        await LoadTriggersAsync();
        var schema = _schema?.Object.Name;
        var snapshot = await _useCases.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(u => u.ExecuteAsync(session, schema, CancellationToken.None));
        if (snapshot.IsSuccess)
        {
            _tables = snapshot.Value.Tables;
            _warnings = snapshot.Value.Warnings;
            UpdateChoices();
        }

        Populate();
    }

    /// <summary>A column to edit in the window: a copy of the selected one, or a new one.</summary>
    public DesignColumn DraftColumn(bool isNew) => !isNew && SelectedColumn is { } column
        ? column.Copy()
        : NewColumn();

    // The first column is usually the key of the table.
    private DesignColumn NewColumn()
    {
        var first = Columns.Count == 0 && IsNewTable;
        return new DesignColumn
        {
            Name = first ? "id" : $"column{(_existing?.Columns.Count ?? 0) + Columns.Count + 1}",
            Type = Types.Count > 0 ? Types[0] : string.Empty,
            PrimaryKey = first,
            NotNull = first,
        };
    }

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
            var before = Columns[index].Name.Trim();
            Columns[index] = draft;
            RenameInLists(before, draft.Name.Trim());
        }

        SelectedColumn = draft;
        Renumber();
    }

    /// <summary>Adds a line, filled in as far as possible, to the list of the selected tab; columns go through their window.</summary>
    public void AddItem()
    {
        var names = ColumnNames();
        var free = Columns.FirstOrDefault(c => !c.PrimaryKey && c.Name.Trim().Length > 0)?.Name.Trim() ?? names.FirstOrDefault() ?? string.Empty;
        switch (SelectedTab)
        {
            case 1:
                var key = new DesignKey { Choices = names, Columns = free };
                Suggest(key);
                Keys.Add(SelectedKey = key);
                break;
            case 2 when HasForeignKeys:
                var (column, table) = GuessReference();
                var foreignKey = new DesignForeignKey { Choices = names, TableChoices = TableNames(), Columns = column ?? free };
                ForeignKeys.Add(SelectedForeignKey = foreignKey);
                foreignKey.ReferencedTable = table ?? string.Empty;
                Suggest(foreignKey);
                break;
            case 3 when HasIndexes:
                var index = new DesignIndex { Choices = names, Columns = free };
                Suggest(index);
                Indexes.Add(SelectedIndex = index);
                break;
        }
    }

    // "cliente_id", "id_cliente" or "clienteId" points at the table "cliente" or "clientes".
    private (string? Column, string? Table) GuessReference()
    {
        foreach (var column in ColumnNames())
        {
            var stem = column.StartsWith("id_", StringComparison.OrdinalIgnoreCase) ? column[3..]
                : column.EndsWith("_id", StringComparison.OrdinalIgnoreCase) ? column[..^3]
                : column.EndsWith("Id", StringComparison.Ordinal) && column.Length > 2 ? column[..^2]
                : null;
            var table = stem is null ? null : TableNames().FirstOrDefault(n =>
                n.Equals(stem, StringComparison.OrdinalIgnoreCase) || n.Equals(stem + "s", StringComparison.OrdinalIgnoreCase));
            if (table is not null)
            {
                return (column, table);
            }
        }

        return (null, null);
    }

    [RelayCommand]
    private void Remove()
    {
        switch (SelectedTab)
        {
            case ColumnsTab when SelectedColumn is { } column:
                Columns.Remove(column);
                RenameInLists(column.Name.Trim(), null);
                RemoveEmptied(Keys, k => !k.IsCheck && Split(k.Columns).Length == 0);
                RemoveEmptied(ForeignKeys, k => Split(k.Columns).Length == 0);
                RemoveEmptied(Indexes, i => Split(i.Columns).Length == 0);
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
    private void AddVirtual(ObservableCollection<DesignVirtual> list)
    {
        var item = new DesignVirtual { Choices = list == VirtualReferences ? [] : ColumnNames(), TableChoices = TableNames(), Types = Types };
        if (list == VirtualColumns)
        {
            item.Name = $"virtual_{list.Count + 1}";
            item.Columns = Types.Count > 0 ? Types[0] : string.Empty;
        }
        else if (list == VirtualKeys)
        {
            item.Name = $"vk_{TableName.Trim()}_{list.Count + 1}";
        }

        list.Add(item);
    }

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
        TableName = _existing?.Name ?? "NewTable";
        Comment = string.Empty;
        Strict = false;
        foreach (var list in new System.Collections.IList[] { Columns, Keys, ForeignKeys, Indexes, VirtualColumns, VirtualKeys, VirtualForeignKeys, VirtualReferences })
        {
            list.Clear();
        }

        Ddl = string.Empty;
        Populate();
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

    // A table that exists and was not read must never be drawn as a new one.
    private bool CanSave() => Profile is not null && (IsNewTable || _existing is not null) && !IsLoading && !Workspace.IsReadOnly && !IsBusy && !IsCreated && TableName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        _ddlVersion++; // A scheduled refresh must not answer after this one.
        var issues = Issues();
        if (issues.Count > 0)
        {
            Status = string.Join('\n', issues);
            return;
        }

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
            UserNotices.Remember(true, Status);
            return;
        }

        var outcome = result.Value;
        if (outcome.Status == SyncStatus.Applied)
        {
            IsCreated = true;
            Status = Strings.Format(IsNewTable ? Strings.DesignerCreated : Strings.DesignerAltered, request.Design.Table.Name);
            UserNotices.Remember(false, Status);
            await ReloadAsync();
        }
        else
        {
            Status = outcome.Status == SyncStatus.PartiallyApplied
                ? Strings.Format(Strings.DesignerPartial, outcome.StepsApplied, outcome.StepsTotal, Messages.Translate(outcome.Message))
                : Messages.Translate(outcome.Message);
            UserNotices.Remember(true, Status);
            if (outcome.StepsApplied > 0)
            {
                await ReloadAsync();
            }
        }
    }

    private Task ReloadAsync() => _existingNode?.ReloadChildrenAsync() ?? _schema?.ReloadChildrenAsync() ?? Workspace.RefreshObjectsAsync();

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

    partial void OnTableNameChanged(string value)
    {
        foreach (var item in Keys.Cast<object>().Concat(ForeignKeys).Concat(Indexes))
        {
            Suggest(item);
        }

        Changed();
    }

    partial void OnCommentChanged(string value) => Changed();

    partial void OnStrictChanged(bool value) => Changed();

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var item in e.OldItems?.OfType<INotifyPropertyChanged>() ?? [])
        {
            item.PropertyChanged -= OnItemChanged;
        }

        foreach (var item in e.NewItems?.OfType<INotifyPropertyChanged>() ?? [])
        {
            item.PropertyChanged += OnItemChanged;
        }

        if (!ReferenceEquals(sender, VirtualReferences))
        {
            Changed();
        }
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        var property = e.PropertyName ?? string.Empty;
        if (property.EndsWith("Choices", StringComparison.Ordinal) || property is nameof(DesignColumn.Position) or nameof(DesignKey.IsCheck) or nameof(DesignColumn.FullType))
        {
            return;
        }

        switch (sender)
        {
            case DesignVirtual reference:
                if (property == nameof(DesignVirtual.Name))
                {
                    reference.Choices = ColumnsOf(reference.Name);
                }

                return;
            case DesignKey key when property == nameof(DesignKey.Kind):
                key.Columns = key.IsCheck ? string.Empty : ColumnNames().FirstOrDefault() ?? string.Empty;
                Suggest(key);
                break;
            case DesignForeignKey foreignKey when property == nameof(DesignForeignKey.ReferencedTable):
                var target = Find(foreignKey.ReferencedTable);
                foreignKey.ReferencedChoices = target?.Columns.Select(c => c.Name).ToList() ?? [];
                foreignKey.ReferencedColumns = string.Join(", ", target?.PrimaryKey?.Columns ?? []);
                Suggest(foreignKey);
                break;
            case not DesignColumn when property != nameof(DesignKey.Name):
                Suggest(sender!);
                break;
        }

        Changed();
    }

    // Names follow what is chosen until the user writes one of their own.
    private void Suggest(object item)
    {
        if (item is DesignKey { Origin: not null } or DesignForeignKey { Origin: not null } or DesignIndex { Origin: not null })
        {
            return;
        }

        var table = TableName.Trim();
        static string Name(params string[] parts)
        {
            var name = string.Join('_', parts.Where(p => p.Length > 0));
            return name.Length > 60 ? name[..60] : name;
        }

        static string Joined(string columns) => string.Join('_', Split(columns));

        switch (item)
        {
            case DesignKey key when key.Name.Length == 0 || key.Name == key.SuggestedName:
                key.Name = key.SuggestedName = key.IsCheck ? Name("ck", table, $"{Keys.IndexOf(key) + 1}") : Name("uq", table, Joined(key.Columns));
                break;
            case DesignForeignKey foreignKey when foreignKey.Name.Length == 0 || foreignKey.Name == foreignKey.SuggestedName:
                foreignKey.Name = foreignKey.SuggestedName = Name("fk", table, foreignKey.ReferencedTable ?? string.Empty);
                break;
            case DesignIndex index when index.Name.Length == 0 || index.Name == index.SuggestedName:
                index.Name = index.SuggestedName = Name("ix", table, Joined(index.Columns));
                break;
        }
    }

    private void RenameInLists(string before, string? after)
    {
        if (before.Length == 0 || before == after)
        {
            return;
        }

        string Replace(string columns) => string.Join(", ", Split(columns).Select(c => c == before ? after : c).Where(c => !string.IsNullOrEmpty(c)));
        foreach (var key in Keys.Where(k => !k.IsCheck))
        {
            key.Columns = Replace(key.Columns);
        }

        foreach (var foreignKey in ForeignKeys)
        {
            foreignKey.Columns = Replace(foreignKey.Columns);
        }

        foreach (var index in Indexes)
        {
            index.Columns = Replace(index.Columns);
        }
    }

    private static void RemoveEmptied<T>(ObservableCollection<T> list, Func<T, bool> emptied)
    {
        foreach (var item in list.Where(emptied).ToList())
        {
            list.Remove(item);
        }
    }

    private List<string> ColumnNames() =>
        [.. Columns.Select(c => c.Name.Trim()).Where(n => n.Length > 0).Distinct()];

    private List<string> TableNames() =>
        [.. _tables.Select(t => t.Name).Union(_existing?.ForeignKeys.Select(f => f.ReferencedTable) ?? []).Order(StringComparer.CurrentCultureIgnoreCase)];

    private SchemaTable? Find(string? name) => _tables.FirstOrDefault(t => t.Name == name);

    private List<string> ColumnsOf(string? table) => Find(table)?.Columns.Select(c => c.Name).ToList() ?? [];

    private void UpdateChoices()
    {
        var columns = ColumnNames();
        var tables = TableNames();
        foreach (var key in Keys)
        {
            key.Choices = columns;
        }

        foreach (var index in Indexes)
        {
            index.Choices = columns;
        }

        foreach (var foreignKey in ForeignKeys)
        {
            (foreignKey.Choices, foreignKey.TableChoices) = (columns, tables);
        }

        foreach (var item in VirtualColumns.Concat(VirtualKeys).Concat(VirtualForeignKeys))
        {
            (item.Choices, item.TableChoices, item.Types) = (columns, tables, Types);
        }

        foreach (var reference in VirtualReferences)
        {
            reference.TableChoices = tables;
        }
    }

    // Anything drawn changes the DDL, and a confirmation asked for the old one no longer applies.
    private void Changed()
    {
        UpdateChoices();
        CancelConfirmation();
        if (Profile is null || IsCreated)
        {
            return;
        }

        Loading = RefreshLaterAsync(++_ddlVersion);
    }

    private async Task RefreshLaterAsync(int version)
    {
        await Task.Delay(200); // Not once for each letter typed.
        if (version == _ddlVersion)
        {
            await PreviewAsync();
        }
    }

    // What is still missing, in the words of the screen; incomplete lines stay out of the DDL.
    private List<string> Issues()
    {
        var issues = new List<string>();
        if (Columns.Count == 0 && IsNewTable)
        {
            issues.Add(Strings.DesignerNeedColumn);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!IsNewTable && Columns.Any(c => c.Origin is { } original && c.AutoIncrement != original.IsIdentity))
        {
            issues.Add(Strings.DesignerIdentityUnchangeable);
        }

        for (var i = 0; i < Columns.Count; i++)
        {
            var name = Columns[i].Name.Trim();
            if (name.Length == 0)
            {
                issues.Add(Strings.Format(Strings.DesignerColumnUnnamed, i + 1));
            }
            else if (!seen.Add(name))
            {
                issues.Add(Strings.Format(Strings.DesignerColumnRepeated, name));
            }
        }

        for (var i = 0; i < Keys.Count; i++)
        {
            if (!IsComplete(Keys[i]))
            {
                issues.Add(Strings.Format(Keys[i].IsCheck ? Strings.DesignerCheckIncomplete : Strings.DesignerKeyIncomplete, i + 1));
            }
        }

        for (var i = 0; i < ForeignKeys.Count; i++)
        {
            if (!IsComplete(ForeignKeys[i]))
            {
                issues.Add(Strings.Format(Strings.DesignerForeignIncomplete, i + 1));
            }
        }

        for (var i = 0; i < Indexes.Count; i++)
        {
            if (!IsComplete(Indexes[i]))
            {
                issues.Add(Strings.Format(Strings.DesignerIndexIncomplete, i + 1));
            }
        }

        issues.AddRange(Risks());
        return issues;
    }

    private static bool IsComplete(DesignKey key) => key.IsCheck ? !string.IsNullOrWhiteSpace(key.Columns) : Split(key.Columns).Length > 0;

    private static bool IsComplete(DesignForeignKey key) => !string.IsNullOrWhiteSpace(key.ReferencedTable)
        && Split(key.Columns).Length > 0 && Split(key.Columns).Length == Split(key.ReferencedColumns).Length;

    private static bool IsComplete(DesignIndex index) => !string.IsNullOrWhiteSpace(index.Name) && Split(index.Columns).Length > 0;

    private static string[] Split(string? text) => text?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    private async Task<SyncPreviewDto?> PreviewAsync()
    {
        if (Profile is null || IsCreated)
        {
            return null;
        }

        var issues = Issues();
        if (IsNewTable && !Columns.Any(c => c.Name.Trim().Length > 0))
        {
            Ddl = string.Empty;
            Status = string.Join('\n', issues);
            return null;
        }

        var version = _ddlVersion;
        var request = Request(null);
        if (request.Design is EditTableChange { Changes.Count: 0 })
        {
            Ddl = string.Empty;
            Status = string.Join('\n', issues.Append(Strings.DesignerNothingChanged));
            return null;
        }
        var preview = await _useCases.RunAsync<ITableDesignUseCases, Result<SyncPreviewDto>>(u => u.PreviewAsync(request, CancellationToken.None));
        if (version != _ddlVersion)
        {
            return null;
        }

        if (preview.IsFailure)
        {
            Ddl = string.Empty;
            Status = string.Join('\n', issues.Append(Describe(preview.Error!)));
            return null;
        }

        var script = preview.Value.Plan.Script;
        Ddl = string.Join("\n\n", script.Statements.Select(s => s.Text + ";"));
        var messages = issues.Concat(script.Notes.Select(n => Messages.Translate(n.Message))).ToList();
        if (Workspace.IsReadOnly)
        {
            messages.Insert(0, Strings.DesignerReadOnly);
        }

        Status = messages.Count > 0 ? string.Join('\n', messages) : null;
        return preview.Value;
    }

    private static string Describe(Error error) => error.Code switch
    {
        "ddl.type_invalid" => Strings.DesignerTypeInvalid,
        "ddl.expression_invalid" => Strings.DesignerExpressionInvalid,
        "ddl.name_invalid" => Strings.DesignerNameInvalid,
        _ => ErrorTexts.Describe(error.Code, error.Message),
    };

    private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private SchemaTable Drawn(SchemaTable? existing)
    {
        var schema = _schema?.Object.Name;
        var named = Columns.Where(c => c.Name.Trim().Length > 0).DistinctBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
        var columns = named.Select(c => new SchemaColumn(
            c.Name.Trim(), c.FullType, null, null, null, null, !c.NotNull, Optional(c.DefaultValue), c.AutoIncrement && HasIdentity)).ToList();
        var primary = named.Where(c => c.PrimaryKey).Select(c => c.Name.Trim()).ToList();
        var uniques = named.Where(c => c.Unique).Select(c => new SchemaKey(null, [c.Name.Trim()]))
            .Concat(Keys.Where(k => !k.IsCheck && IsComplete(k)).Select(k => new SchemaKey(Optional(k.Name), Split(k.Columns)))).ToList();
        var foreignKeys = ForeignKeys.Where(IsComplete).Select(f => new SchemaForeignKey(
            Optional(f.Name), Split(f.Columns), schema, f.ReferencedTable.Trim(), Split(f.ReferencedColumns), f.OnDelete, f.OnUpdate)).ToList();
        var indexes = Indexes.Where(IsComplete).Select(i => new SchemaIndex(i.Name.Trim(), Split(i.Columns), i.Unique)).ToList();
        var checks = Keys.Where(k => k.IsCheck && IsComplete(k)).Select(k => new SchemaCheck(Optional(k.Name), k.Columns.Trim())).ToList();
        return new SchemaTable(
            existing?.Schema ?? schema, TableName.Trim(), columns, primary.Count > 0 ? new SchemaKey(null, primary) : null, uniques, foreignKeys, indexes, checks);
    }

    private CreateTableRequest Request(string? token)
    {
        var table = Drawn(_existing);
        var comments = Columns.Where(c => c.Name.Trim().Length > 0 && !string.IsNullOrWhiteSpace(c.Comment))
            .DistinctBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Name.Trim(), c => c.Comment);
        ISchemaChange change = _existing is null
            ? new DesignTableChange(table, Optional(Comment), comments, Strict && HasStrict)
            : new EditTableChange(_existing, Changes(_existing, table));
        return new CreateTableRequest(Workspace.Session.SessionId.Value, change, token);
    }

    private void Renumber()
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            Columns[i].Position = i + 1;
        }
    }
}
