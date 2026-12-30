using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Model;

/// <summary>One line of the structure tree: a table, a column, a key, an index or a check.</summary>
public sealed class ModelNodeViewModel(string name, string detail, IEnumerable<ModelNodeViewModel>? children = null, string? id = null) : ViewModelBase
{
    /// <summary>Key of the table this line is (the one the diagram uses); <c>null</c> for the lines below a table.</summary>
    public string? Id { get; } = id;

    /// <summary>What the line is.</summary>
    public string Name { get; } = name;

    /// <summary>Type, nullability and the like.</summary>
    public string Detail { get; } = detail;

    /// <summary>Lines below this one.</summary>
    public ObservableCollection<ModelNodeViewModel> Children { get; } = [.. children ?? []];
}

/// <summary>
/// The Model page (RF-MDA-040, ADR-MDA-025): reads the structure of an open connection into a
/// <see cref="SchemaSnapshot"/>, shows it as a tree (the accessible alternative to the diagram) and saves it to,
/// or opens it from, a model file. It never changes a database.
/// </summary>
public sealed partial class ModelViewModel(
    IUseCaseRunner useCases,
    WorkspaceHost workspaces,
    ISchemaModelSerializer serializer,
    IModelFileService files,
    IErDiagramService diagrams,
    IDiagramImageRenderer images,
    IDataDictionaryService dictionary) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavModel;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The connection to read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCommand))]
    private SessionWorkspaceViewModel? _selectedConnection;

    /// <summary>"All" followed by the schemas of the selected connection; only "All" for databases without schemas.</summary>
    public ObservableCollection<ChoiceItem> Schemas { get; } = [];

    /// <summary>The schema to read; "All" (empty value) reads every user schema.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedSchema;

    /// <summary>Whether there is a schema to choose.</summary>
    public bool HasSchemas => Schemas.Count > 1;

    /// <summary>The last load of the schema list.</summary>
    public Task SchemaListTask { get; private set; } = Task.CompletedTask;

    private int _schemaLoad;

    partial void OnSelectedConnectionChanged(SessionWorkspaceViewModel? value) => SchemaListTask = LoadSchemasAsync(value);

    private async Task LoadSchemasAsync(SessionWorkspaceViewModel? connection)
    {
        var load = ++_schemaLoad;
        Schemas.Clear();
        Schemas.Add(new ChoiceItem(string.Empty, Strings.ModelSchemaAll));
        SelectedSchema = Schemas[0];
        OnPropertyChanged(nameof(HasSchemas));

        // In MySQL and MariaDB a schema is a database, and SQLite has only the file.
        if (connection is null || connection.DialectId is "mysql" or "mariadb" or "sqlite")
        {
            return;
        }

        var sessionId = connection.Session.SessionId.Value;
        var roots = await ListObjectsAsync(sessionId, null);
        var names = roots.Where(o => o.Kind == DatabaseObjectKind.Schema).Select(o => o.Name).ToList();
        foreach (var catalog in roots.Where(o => o.Kind == DatabaseObjectKind.Catalog))
        {
            names.AddRange((await ListObjectsAsync(sessionId, catalog.Id)).Where(o => o.Kind == DatabaseObjectKind.Schema).Select(o => o.Name));
        }

        // Another connection was picked while this one was being read.
        if (load != _schemaLoad)
        {
            return;
        }

        foreach (var name in names.Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase))
        {
            Schemas.Add(new ChoiceItem(name, name));
        }

        OnPropertyChanged(nameof(HasSchemas));
    }

    private async Task<IReadOnlyList<DatabaseObject>> ListObjectsAsync(Guid sessionId, string? parentId)
    {
        var page = await useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(sessionId, new MetadataQuery(parentId, null, null, 1_000, null), CancellationToken.None));
        return page.IsSuccess ? page.Value : [];
    }

    /// <summary>The snapshot being shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModel), nameof(IsEmpty), nameof(Summary), nameof(HasWarnings))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ExportMarkdownCommand), nameof(ExportHtmlCommand))]
    private SchemaSnapshot? _snapshot;

    /// <summary>Whether a read is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCommand), nameof(SaveCommand), nameof(OpenCommand), nameof(ExportPngCommand), nameof(ExportSvgCommand), nameof(ExportPdfCommand), nameof(ExportMarkdownCommand), nameof(ExportHtmlCommand))]
    private bool _isBusy;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>The structure: one node per table.</summary>
    public ObservableCollection<ModelNodeViewModel> Tables { get; } = [];

    /// <summary>The diagram of the snapshot, laid out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagram))]
    [NotifyCanExecuteChangedFor(nameof(ExportPngCommand), nameof(ExportSvgCommand), nameof(ExportPdfCommand))]
    private ErDiagramModel? _diagram;

    /// <summary>Key of the table selected in the tree or in the diagram; the two are kept in step.</summary>
    [ObservableProperty]
    private string? _selectedTableId;

    /// <summary>The line selected in the tree.</summary>
    [ObservableProperty]
    private ModelNodeViewModel? _selectedNode;

    /// <summary>Whether a diagram is showing.</summary>
    public bool HasDiagram => Diagram is not null && Diagram.Boxes.Count > 0;

    /// <summary>Title of the diagram area.</summary>
    public string DiagramText => Strings.ModelDiagram;

    /// <summary>Hint on how to use the diagram.</summary>
    public string DiagramHint => Strings.ModelDiagramHint;

    /// <summary>PNG button.</summary>
    public string ExportPngText => Strings.ModelExportPng;

    /// <summary>SVG button.</summary>
    public string ExportSvgText => Strings.ModelExportSvg;

    /// <summary>PDF button.</summary>
    public string ExportPdfText => Strings.ModelExportPdf;

    /// <summary>What the reader left out or could not read.</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    /// <summary>Whether a snapshot is showing.</summary>
    public bool HasModel => Snapshot is not null;

    /// <summary>Whether there is nothing to show yet.</summary>
    public bool IsEmpty => Snapshot is null;

    /// <summary>Whether the read left something out.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>Relational connectors a script can be generated for.</summary>
    public ObservableCollection<ChoiceItem> ScriptTargets { get; } = [];

    /// <summary>The dialect chosen for the script.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateScriptCommand))]
    private ChoiceItem? _selectedScriptTarget;

    /// <summary>The generated DDL (a preview; it is never run).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScript))]
    private string _scriptText = string.Empty;

    /// <summary>Warnings and incompatibilities of the generated DDL.</summary>
    public ObservableCollection<string> ScriptNotes { get; } = [];

    /// <summary>Whether a script is showing.</summary>
    public bool HasScript => ScriptText.Length > 0;

    /// <summary>Whether the script has notes.</summary>
    public bool HasScriptNotes => ScriptNotes.Count > 0;

    /// <summary>Label of the target list.</summary>
    public string ScriptTargetLabel => Strings.ModelScriptTarget;

    /// <summary>Generate button.</summary>
    public string ScriptGenerateText => Strings.ModelScriptGenerate;

    /// <summary>Title of the script preview.</summary>
    public string ScriptTitle => Strings.ModelScriptTitle;

    /// <summary>Title of the script notes.</summary>
    public string ScriptNotesText => Strings.ModelScriptNotes;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.ModelIntro;

    /// <summary>Whether the warnings of the reading show; they start minimized, so the diagram has the room.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningsToggleText))]
    private bool _isWarningsExpanded;

    /// <summary>Label of the button that shows or hides the warnings.</summary>
    public string WarningsToggleText => IsWarningsExpanded ? Strings.PanelMinimize : Strings.PanelMaximize;

    [RelayCommand]
    private void ToggleWarnings() => IsWarningsExpanded = !IsWarningsExpanded;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.ModelConnection;

    /// <summary>Label of the schema filter.</summary>
    public string SchemaFilterLabel => Strings.ModelSchemaFilter;

    /// <summary>Read button.</summary>
    public string ReadText => Strings.ModelRead;

    /// <summary>Save button.</summary>
    public string SaveText => Strings.ModelSave;

    /// <summary>Open button.</summary>
    public string OpenText => Strings.ModelOpen;

    /// <summary>Title of the warnings list.</summary>
    public string WarningsText => Strings.ModelWarnings;

    /// <summary>Text shown while there is no model.</summary>
    public string EmptyText => Strings.ModelEmpty;

    /// <summary>Accessible name of the structure tree.</summary>
    public string TreeText => Strings.ModelTree;

    /// <summary>Dialect, version and database of the snapshot.</summary>
    public string Summary => Snapshot is null
        ? string.Empty
        : Strings.Format(Strings.ModelSummary, Snapshot.Dialect, Snapshot.ServerVersion ?? "?", Snapshot.DatabaseName ?? "?");

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        if (ScriptTargets.Count == 0)
        {
            var connectors = await useCases.RunAsync<IListConnectorsUseCase, IReadOnlyList<ConnectorDto>>(uc => Task.FromResult(uc.Execute()));
            foreach (var connector in connectors.Where(c => c.Family == "Relational"))
            {
                ScriptTargets.Add(new ChoiceItem(connector.Id, connector.DisplayName));
            }
        }

        SelectedConnection ??= Connections.FirstOrDefault();
        if (SelectedConnection is null && Snapshot is null)
        {
            ShowStatus(Strings.ModelNoConnection, error: false);
        }
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        if (SelectedConnection == workspace)
        {
            SelectedConnection = null;
        }
    }

    /// <summary>Reads a connection from scratch for one schema (or all), and selects a table when given.</summary>
    public async Task ShowAsync(SessionWorkspaceViewModel connection, string? schema, string? table)
    {
        SelectedConnection = connection;
        await SchemaListTask;
        SelectedSchema = Schemas.FirstOrDefault(s => s.Value == schema) ?? Schemas.FirstOrDefault();
        if (!ReadCommand.CanExecute(null))
        {
            return;
        }

        await ReadCommand.ExecuteAsync(null);
        if (table is not null && Snapshot is { } read)
        {
            var found = read.Tables.FirstOrDefault(t => t.Name == table && (schema is null || t.Schema is null || t.Schema == schema));
            SelectedTableId = found is null ? null : Qualified(found.Schema, found.Name);
        }
    }

    private bool CanRead() => !IsBusy && SelectedConnection is not null;

    /// <summary>Reads the structure of the selected connection.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (SelectedConnection is not { } connection)
        {
            return;
        }

        IsBusy = true;
        ShowStatus(Strings.ModelReading, error: false);
        try
        {
            var filter = SelectedSchema?.Value ?? string.Empty;
            var result = await useCases.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(
                uc => uc.ExecuteAsync(connection.Session.SessionId.Value, filter.Length == 0 ? null : filter, CancellationToken.None));
            if (result.IsFailure)
            {
                ShowStatus(Messages.Translate(result.Error!.Message), error: true);
                return;
            }

            Show(result.Value);
            ShowStatus(Strings.Format(Strings.ModelReadDone, result.Value.Tables.Count, connection.Title), error: false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanGenerate() => Snapshot is not null && SelectedScriptTarget is not null;

    /// <summary>Generates the DDL of the model for the chosen dialect, as a preview.</summary>
    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private async Task GenerateScriptAsync()
    {
        if (Snapshot is not { } model || SelectedScriptTarget is not { } target)
        {
            return;
        }

        var result = await useCases.RunAsync<IGenerateSchemaScriptUseCase, Result<SchemaScript>>(
            uc => Task.FromResult(uc.Execute(model, target.Value)));
        if (result.IsFailure)
        {
            ShowStatus(Messages.Translate(result.Error!.Message), error: true);
            return;
        }

        var script = result.Value;
        ScriptText = string.Join("\n\n", script.Statements.Select(s => s.Text + ";"));
        ScriptNotes.Clear();
        foreach (var note in script.Notes)
        {
            ScriptNotes.Add($"{(note.Blocking ? Strings.ModelScriptIncompatible : Strings.ModelScriptWarning)}: {note.Target}: {Messages.Translate(note.Message)}");
        }

        OnPropertyChanged(nameof(HasScriptNotes));
        var blocking = script.Notes.Count(n => n.Blocking);
        ShowStatus(
            blocking > 0
                ? Strings.Format(Strings.ModelScriptBlocked, script.Statements.Count, blocking)
                : Strings.Format(Strings.ModelScriptDone, script.Statements.Count, target.Label),
            error: blocking > 0);
    }

    partial void OnSnapshotChanged(SchemaSnapshot? value)
    {
        SelectedScriptTarget = null;
        ScriptText = string.Empty;
        ScriptNotes.Clear();
        OnPropertyChanged(nameof(HasScriptNotes));
        GenerateScriptCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedNodeChanged(ModelNodeViewModel? value)
    {
        if (value?.Id is { } id && id != SelectedTableId)
        {
            SelectedTableId = id;
        }
    }

    partial void OnSelectedTableIdChanged(string? value)
    {
        if (value is null || SelectedNode?.Id == value)
        {
            return;
        }

        SelectedNode = Tables.FirstOrDefault(t => t.Id == value);
    }

    private bool CanExport() => !IsBusy && HasDiagram;

    /// <summary>Exports the diagram as PNG.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportPngAsync() => ExportDiagramAsync("png", d => images.RenderPng(d));

    /// <summary>Exports the diagram as SVG.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportSvgAsync() => ExportDiagramAsync("svg", d => System.Text.Encoding.UTF8.GetBytes(diagrams.ToSvg(d)));

    /// <summary>Exports the diagram as a one-page PDF.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportPdfAsync() => ExportDiagramAsync("pdf", diagrams.ToPdf);

    private async Task ExportDiagramAsync(string extension, Func<ErDiagramModel, byte[]> render)
    {
        if (Diagram is not { } diagram || Snapshot is not { } snapshot)
        {
            return;
        }

        var path = await files.PickDiagramSavePathAsync((snapshot.DatabaseName ?? "model") + "." + extension, extension, CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var written = await files.WriteBytesAsync(path, render(diagram), CancellationToken.None);
        ShowStatus(written.IsFailure ? Messages.Translate(written.Error!.Message) : Strings.Format(Strings.ModelDiagramSaved, path), written.IsFailure);
        UserNotices.Post(false, Status);
    }

    /// <summary>Saves the data dictionary as Markdown.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task ExportMarkdownAsync() => ExportDictionaryAsync("md", dictionary.ToMarkdown);

    /// <summary>Saves the data dictionary as HTML.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task ExportHtmlAsync() => ExportDictionaryAsync("html", dictionary.ToHtml);

    private async Task ExportDictionaryAsync(string extension, Func<SchemaSnapshot, DictionaryLabels, string> render)
    {
        if (Snapshot is not { } snapshot)
        {
            return;
        }

        var path = await files.PickDiagramSavePathAsync((snapshot.DatabaseName ?? "dictionary") + "." + extension, extension, CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var labels = new DictionaryLabels(
            Strings.DictTitle, Strings.DictColumn, Strings.DictType, Strings.DictRequired, Strings.DictDefault, Strings.DictKeys, Strings.DictForeignKeys,
            Strings.DictIndexes, Strings.DictChecks, Strings.DictUnique, Strings.DictPrimaryKey, Strings.DictIdentity, Strings.DictYes, Strings.DictNo, Strings.DictWarnings);
        var written = await files.WriteAsync(path, render(snapshot, labels), CancellationToken.None);
        ShowStatus(written.IsFailure ? Messages.Translate(written.Error!.Message) : Strings.Format(Strings.DictSaved, path), written.IsFailure);
        UserNotices.Post(false, Status);
    }

    private bool CanSave() => !IsBusy && Snapshot is not null;

    /// <summary>Saves the snapshot to a model file.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Snapshot is not { } snapshot)
        {
            return;
        }

        var path = await files.PickSavePathAsync((snapshot.DatabaseName ?? "model") + ISchemaModelSerializer.FileExtension, CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var written = await files.WriteAsync(path, serializer.Serialize(snapshot), CancellationToken.None);
        if (written.IsFailure)
        {
            ShowStatus(Messages.Translate(written.Error!.Message), error: true);
            return;
        }

        ShowStatus(Strings.Format(Strings.ModelSaved, path), error: false);
        UserNotices.Post(false, Status);
    }

    private bool CanOpen() => !IsBusy;

    /// <summary>Opens a model file.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        var path = await files.PickOpenPathAsync(CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var text = await files.ReadAsync(path, CancellationToken.None);
        if (text.IsFailure)
        {
            ShowStatus(Messages.Translate(text.Error!.Message), error: true);
            return;
        }

        var model = serializer.Deserialize(text.Value);
        if (model.IsFailure)
        {
            ShowStatus(Messages.Translate(model.Error!.Message), error: true);
            return;
        }

        Show(model.Value);
        ShowStatus(Strings.Format(Strings.ModelOpened, Path.GetFileName(path), model.Value.Tables.Count), error: false);
    }

    private void Show(SchemaSnapshot snapshot)
    {
        Tables.Clear();
        foreach (var table in snapshot.Tables)
        {
            Tables.Add(NodeOf(table));
        }

        Warnings.Clear();
        foreach (var warning in snapshot.Warnings)
        {
            Warnings.Add(warning.Target is null ? Messages.Translate(warning.Message) : $"{warning.Target}: {Messages.Translate(warning.Message)}");
        }

        Snapshot = snapshot;
        SelectedTableId = null;
        SelectedNode = null;
        Diagram = diagrams.Layout(snapshot);
        OnPropertyChanged(nameof(HasWarnings));
    }

    private void ShowStatus(string message, bool error)
    {
        Status = message;
        StatusIsError = error;
        if (error)
        {
            UserNotices.Post(true, message);
        }
    }

    private static ModelNodeViewModel NodeOf(SchemaTable table)
    {
        var children = new List<ModelNodeViewModel>();
        children.AddRange(table.Columns.Select(ColumnNode));
        if (table.PrimaryKey is { } primary)
        {
            children.Add(new(Strings.ModelPrimaryKey, Join(primary.Columns)));
        }

        children.AddRange(table.UniqueKeys.Select(k => new ModelNodeViewModel(Strings.ModelUniqueKey, Join(k.Columns))));
        children.AddRange(table.ForeignKeys.Select(f => new ModelNodeViewModel(
            Strings.ModelForeignKey,
            $"{Join(f.Columns)} → {Qualified(f.ReferencedSchema, f.ReferencedTable)}{Join(f.ReferencedColumns)} · ON DELETE {f.OnDelete} · ON UPDATE {f.OnUpdate}")));
        children.AddRange(table.Indexes.Select(i => new ModelNodeViewModel(
            i.IsUnique ? Strings.ModelUniqueIndex : Strings.ModelIndex, $"{i.Name} {Join(i.Columns)}")));
        children.AddRange(table.Checks.Select(c => new ModelNodeViewModel(Strings.ModelCheck, c.Name is null ? c.Expression : $"{c.Name}: {c.Expression}")));
        return new ModelNodeViewModel(Qualified(table.Schema, table.Name).TrimEnd('.'), Strings.Format(Strings.ModelColumnCount, table.Columns.Count), children, Qualified(table.Schema, table.Name));
    }

    private static ModelNodeViewModel ColumnNode(SchemaColumn column)
    {
        var parts = new List<string> { column.NativeType };
        if (!column.IsNullable)
        {
            parts.Add(Strings.ModelNotNull);
        }

        if (column.IsIdentity)
        {
            parts.Add(Strings.ModelIdentity);
        }

        if (column.DefaultValue is not null)
        {
            parts.Add(Strings.Format(Strings.ModelDefault, column.DefaultValue));
        }

        return new ModelNodeViewModel(column.Name, string.Join(" · ", parts));
    }

    private static string Join(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";

    private static string Qualified(string? schema, string name) => schema is null ? name : $"{schema}.{name}";
}
