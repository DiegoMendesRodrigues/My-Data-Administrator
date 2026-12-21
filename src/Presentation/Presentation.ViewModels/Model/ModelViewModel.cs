using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Model;

/// <summary>One line of the structure tree: a table, a column, a key, an index or a check.</summary>
public sealed class ModelNodeViewModel(string name, string detail, IEnumerable<ModelNodeViewModel>? children = null) : ViewModelBase
{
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
    IModelFileService files) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavModel;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The connection to read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCommand))]
    private SessionWorkspaceViewModel? _selectedConnection;

    /// <summary>Restricts the read to one schema; empty reads every user schema.</summary>
    [ObservableProperty]
    private string _schemaFilter = string.Empty;

    /// <summary>The snapshot being shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModel), nameof(IsEmpty), nameof(Summary), nameof(HasWarnings))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private SchemaSnapshot? _snapshot;

    /// <summary>Whether a read is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCommand), nameof(SaveCommand), nameof(OpenCommand))]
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

    /// <summary>What the reader left out or could not read.</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    /// <summary>Whether a snapshot is showing.</summary>
    public bool HasModel => Snapshot is not null;

    /// <summary>Whether there is nothing to show yet.</summary>
    public bool IsEmpty => Snapshot is null;

    /// <summary>Whether the read left something out.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.ModelIntro;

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
    public override Task OnNavigatedToAsync()
    {
        SelectedConnection ??= Connections.FirstOrDefault();
        if (SelectedConnection is null && Snapshot is null)
        {
            ShowStatus(Strings.ModelNoConnection, error: false);
        }

        return Task.CompletedTask;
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
            var filter = SchemaFilter.Trim();
            var result = await useCases.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(
                uc => uc.ExecuteAsync(connection.Session.SessionId.Value, filter.Length == 0 ? null : filter, CancellationToken.None));
            if (result.IsFailure)
            {
                ShowStatus(result.Error!.Message, error: true);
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
            ShowStatus(written.Error!.Message, error: true);
            return;
        }

        ShowStatus(Strings.Format(Strings.ModelSaved, path), error: false);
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
            ShowStatus(text.Error!.Message, error: true);
            return;
        }

        var model = serializer.Deserialize(text.Value);
        if (model.IsFailure)
        {
            ShowStatus(model.Error!.Message, error: true);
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
            Warnings.Add(warning.Target is null ? warning.Message : $"{warning.Target}: {warning.Message}");
        }

        Snapshot = snapshot;
        OnPropertyChanged(nameof(HasWarnings));
    }

    private void ShowStatus(string message, bool error)
    {
        Status = message;
        StatusIsError = error;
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
        return new ModelNodeViewModel(Qualified(table.Schema, table.Name).TrimEnd('.'), Strings.Format(Strings.ModelColumnCount, table.Columns.Count), children);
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
