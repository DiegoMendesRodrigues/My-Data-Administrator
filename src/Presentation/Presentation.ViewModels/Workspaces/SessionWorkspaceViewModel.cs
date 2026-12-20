using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// One open session: object explorer, SQL document and results (EFT stage 1 vertical flow). The SQL
/// text is an <see cref="IEditorDocument"/>, so this view model does not know the editor component
/// (ADR-MDA-001).
/// </summary>
public sealed partial class SessionWorkspaceViewModel : PageViewModel, IEditorCompletionSource
{
    private const int MetadataPageSize = 1000;

    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _host;
    private readonly IStatementSplitter _splitter;
    private readonly ISqlDialectRegistry _dialects;
    private readonly ISqlCompletionService _completion;
    private bool _metadataLoaded;
    private bool _documentHasText;

    /// <summary>Creates the workspace of an open session.</summary>
    public SessionWorkspaceViewModel(
        IUseCaseRunner useCases,
        WorkspaceHost host,
        SessionDescriptor session,
        ConnectionProfileDto profile,
        IEditorDocument document,
        IStatementSplitter splitter,
        ISqlDialectRegistry dialects,
        ISqlCompletionService completion)
    {
        _completion = completion;
        _splitter = splitter;
        _dialects = dialects;
        _useCases = useCases;
        _host = host;
        Session = session;
        Profile = profile;
        Document = document;
        _documentHasText = document.Length > 0;
        document.Changed += OnDocumentChanged;
    }

    /// <summary>The SQL text. There is no <c>string</c> property bound to each key stroke (large documents).</summary>
    public IEditorDocument Document { get; }

    /// <summary>The open session.</summary>
    public SessionDescriptor Session { get; }

    /// <summary>The connection profile.</summary>
    public ConnectionProfileDto Profile { get; }

    /// <inheritdoc />
    public override string Title => Profile.Name;

    /// <summary>Server identity, version and environment.</summary>
    public string Subtitle => $"{Profile.ConnectorId} · {Session.ServerIdentity} {Session.ServerVersion} · {Profile.Environment}";

    /// <summary>Whether the connection is read-only.</summary>
    public bool IsReadOnly => Profile.ReadOnly;

    /// <summary>Top-level objects (schemas, catalogs...).</summary>
    public ObservableCollection<MetadataNodeViewModel> Objects { get; } = [];

    /// <summary>Properties of the selected object (RF-MDA-011).</summary>
    public ObservableCollection<PropertyItemViewModel> Properties { get; } = [];

    /// <summary>Result sets of the last execution.</summary>
    public ObservableCollection<ResultGridViewModel> Results { get; } = [];

    /// <summary>Object selected in the explorer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(ShowDdlCommand))]
    private MetadataNodeViewModel? _selectedNode;

    /// <summary>Text that filters the loaded objects of the explorer.</summary>
    [ObservableProperty]
    private string _objectFilter = string.Empty;

    /// <summary>DDL of the selected object, once requested.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDdl))]
    [NotifyCanExecuteChangedFor(nameof(CopyDdlToEditorCommand))]
    private string? _ddl;

    /// <summary>Why the DDL is not available.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDdlMessage))]
    private string? _ddlMessage;

    /// <summary>Selected result set.</summary>
    [ObservableProperty]
    private ResultGridViewModel? _selectedResult;

    /// <summary>Outcome of the last execution.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> reports a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Metadata load error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMetadataError))]
    private string? _metadataError;

    /// <summary>Whether a statement is running.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>Whether <see cref="Status"/> is set.</summary>
    public bool HasStatus => Status is not null;

    /// <summary>Whether <see cref="MetadataError"/> is set.</summary>
    public bool HasMetadataError => MetadataError is not null;

    /// <summary>Whether an object is selected.</summary>
    public bool HasSelection => SelectedNode is { IsPlaceholder: false };

    /// <summary>Whether <see cref="Ddl"/> is set.</summary>
    public bool HasDdl => Ddl is not null;

    /// <summary>Whether <see cref="DdlMessage"/> is set.</summary>
    public bool HasDdlMessage => DdlMessage is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label.</summary>
    public string ObjectsText => Strings.WorkspaceObjects;

    /// <summary>Label.</summary>
    public string SqlHintText => Strings.WorkspaceSqlHint;

    /// <summary>Label.</summary>
    public string ExecuteText => Strings.WorkspaceExecute;

    /// <summary>Label.</summary>
    public string CancelText => Strings.WorkspaceCancel;

    /// <summary>Label.</summary>
    public string CloseText => Strings.WorkspaceClose;

    /// <summary>Label.</summary>
    public string ReadOnlyText => Strings.WorkspaceReadOnly;

    /// <summary>Label.</summary>
    public string FilterText => Strings.WorkspaceFilter;

    /// <summary>Label.</summary>
    public string PropertiesText => Strings.WorkspaceProperties;

    /// <summary>Label.</summary>
    public string ShowDdlText => Strings.WorkspaceShowDdl;

    /// <summary>Label.</summary>
    public string DdlToEditorText => Strings.WorkspaceDdlToEditor;

    /// <summary>Label.</summary>
    public string SelectObjectText => Strings.WorkspaceSelectObject;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        if (_metadataLoaded)
        {
            return;
        }

        _metadataLoaded = true;
        var roots = await LoadChildrenAsync(null);
        foreach (var node in roots)
        {
            Objects.Add(node);
        }
    }

    /// <summary>Loads the children of <paramref name="parent"/> (or the roots).</summary>
    internal async Task<IReadOnlyList<MetadataNodeViewModel>> LoadChildrenAsync(MetadataNodeViewModel? parent)
    {
        var query = new MetadataQuery(parent?.Object.Id, null, null, MetadataPageSize, null);
        var result = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, query, CancellationToken.None));

        if (result.IsFailure)
        {
            MetadataError = Strings.Format(Strings.WorkspaceMetadataFailed, result.Error.Message);
            return [];
        }

        MetadataError = null;
        return [.. result.Value.Select(o => new MetadataNodeViewModel(this, o))];
    }

    /// <summary>Applies <see cref="ObjectFilter"/> again, e.g. after children load.</summary>
    internal void ReapplyFilter()
    {
        var filter = ObjectFilter.Trim();
        foreach (var node in Objects)
        {
            node.ApplyFilter(filter);
        }
    }

    partial void OnObjectFilterChanged(string value) => ReapplyFilter();

    partial void OnSelectedNodeChanged(MetadataNodeViewModel? value)
    {
        Ddl = null;
        DdlMessage = null;
        Properties.Clear();
        if (value is null || value.IsPlaceholder)
        {
            return;
        }

        var o = value.Object;
        Add(Strings.PropertyName, o.Name);
        Add(Strings.PropertyKind, o.Kind.ToString());
        Add(Strings.PropertySchema, o.Schema);
        Add(Strings.PropertyDataType, o.DataType);
        Add(Strings.PropertyNullable, YesNo(o.IsNullable));
        Add(Strings.PropertyPrimaryKey, YesNo(o.IsPrimaryKey));
        foreach (var (name, extra) in o.Properties)
        {
            Add(name, extra);
        }

        Add(Strings.PropertyId, o.Id);

        void Add(string name, string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Properties.Add(new PropertyItemViewModel(name, text));
            }
        }

        static string? YesNo(bool? flag) => flag is null ? null : flag.Value ? Strings.PropertyYes : Strings.PropertyNo;
    }

    private bool CanShowDdl() => HasSelection;

    /// <summary>Loads the DDL of the selected object (RF-MDA-011).</summary>
    [RelayCommand(CanExecute = nameof(CanShowDdl), AllowConcurrentExecutions = false)]
    private async Task ShowDdlAsync()
    {
        var node = SelectedNode!;
        Ddl = null;
        DdlMessage = null;
        var result = await _useCases.RunAsync<IGetCreateScriptUseCase, Result<string>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, node.Object.Id, CancellationToken.None));
        if (!ReferenceEquals(node, SelectedNode))
        {
            return;
        }

        if (result.IsSuccess)
        {
            Ddl = result.Value;
            return;
        }

        // Unsupported is not a failure of this object: say so plainly (RF-MDA-015).
        DdlMessage = result.IsUnsupported ? Strings.WorkspaceDdlUnsupported : Strings.Format(Strings.WorkspaceDdlFailed, result.Error.Message);
    }

    private bool CanCopyDdl() => Ddl is not null;

    /// <summary>Puts the DDL in the SQL editor, where it runs through the normal flow.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyDdl))]
    private void CopyDdlToEditor() => Document.SetText(Ddl!);

    /// <summary>
    /// Suggestions for Ctrl+Space (RF-MDA-021): keywords plus the objects the explorer has loaded; after
    /// <c>name.</c> the children of that object are loaded first, so a table's columns appear on demand.
    /// </summary>
    public async Task<EditorCompletion?> GetCompletionAsync(CancellationToken cancellationToken)
    {
        var text = Document.GetText();
        var dialect = _dialects.Resolve(Profile.ConnectorId).Id;
        var context = _completion.Analyze(dialect, text, Document.CaretOffset);
        if (!context.CanComplete)
        {
            return null;
        }

        if (context.Qualifier is { } qualifier)
        {
            foreach (var node in Flatten(Objects).Where(n => IsQualifier(n.Object.Kind)
                && string.Equals(n.Object.Name, qualifier, StringComparison.OrdinalIgnoreCase)))
            {
                await node.EnsureLoadedAsync();
            }
        }

        var known = new List<SqlKnownObject>();
        CollectKnown(Objects, null, known);
        cancellationToken.ThrowIfCancellationRequested();
        var items = await Task.Run(() => _completion.Complete(dialect, text, context, known), cancellationToken);
        return new EditorCompletion(
            context.ReplaceStart,
            context.ReplaceLength,
            [.. items.Select(i => new EditorCompletionItem(i.Label, i.InsertText, i.Kind.ToString().ToLowerInvariant(), i.Detail))]);
    }

    private static bool IsQualifier(DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema or DatabaseObjectKind.Table
            or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

    private static IEnumerable<MetadataNodeViewModel> Flatten(IEnumerable<MetadataNodeViewModel> nodes)
    {
        foreach (var node in nodes.Where(n => !n.IsPlaceholder))
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static void CollectKnown(IEnumerable<MetadataNodeViewModel> nodes, string? parent, List<SqlKnownObject> known)
    {
        foreach (var node in nodes.Where(n => !n.IsPlaceholder))
        {
            SqlCompletionKind? kind = node.Object.Kind switch
            {
                DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema => SqlCompletionKind.Schema,
                DatabaseObjectKind.Table => SqlCompletionKind.Table,
                DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView => SqlCompletionKind.View,
                DatabaseObjectKind.Column => SqlCompletionKind.Column,
                _ => null,
            };

            if (kind is { } k)
            {
                known.Add(new SqlKnownObject(node.Object.Name, k, parent, node.Detail.Length == 0 ? null : node.Detail));
            }

            CollectKnown(node.Children, node.Object.Name, known);
        }
    }

    private void AddResults(QueryExecutionSummaryDto summary)
    {
        for (var i = 0; i < summary.ResultPages.Count; i++)
        {
            Results.Add(new ResultGridViewModel(i + 1, summary.ResultPages[i]));
        }

        SelectedResult = Results.FirstOrDefault();
    }

    private bool CanExecute() => _documentHasText;

    // Only a change between empty and not empty matters, never each key stroke.
    private void OnDocumentChanged(object? sender, EditorDocumentChangedEventArgs e)
    {
        var hasText = Document.Length > 0;
        if (hasText != _documentHasText)
        {
            _documentHasText = hasText;
            ExecuteCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanExecute), IncludeCancelCommand = true, AllowConcurrentExecutions = false)]
    private async Task ExecuteAsync(bool? currentStatement, CancellationToken cancellationToken)
    {
        // The selection runs when there is one; otherwise the statement under the caret (Ctrl+Enter) or the
        // whole script (F5 and the button), RF-MDA-022.
        var selection = Document.Selection;
        var selected = !selection.IsEmpty;
        var mode = selected ? QueryExecutionMode.SelectedText : currentStatement == true ? QueryExecutionMode.CurrentStatement : QueryExecutionMode.Script;
        string sql;
        if (selected)
        {
            sql = Document.GetText(selection.Start, selection.Length);
        }
        else if (mode == QueryExecutionMode.CurrentStatement)
        {
            var text = Document.GetText();
            var split = _splitter.Split(_dialects.Resolve(Profile.ConnectorId).Id, text);
            sql = CurrentStatementLocator.Find(split.Statements, Document.CaretOffset) is { } span ? text.Substring(span.Start, span.Length) : text;
        }
        else
        {
            sql = Document.GetText();
        }

        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        IsRunning = true;
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        Results.Clear();
        try
        {
            var request = new QueryExecutionRequest(
                Session.SessionId.Value, sql, mode, null, new Dictionary<string, object?>());
            var result = await _useCases.RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(
                uc => uc.ExecuteAsync(request, null, cancellationToken));

            if (result.IsCancelled)
            {
                Status = Strings.WorkspaceCancelled;
                return;
            }

            if (result.IsFailure)
            {
                StatusIsError = true;
                Status = Strings.Format(Strings.WorkspaceFailed, result.Error.Message);
                return;
            }

            if (!result.Value.Succeeded)
            {
                // A script stops at the first failure; the result sets of the statements before it stay visible.
                var failed = result.Value;
                AddResults(failed);
                StatusIsError = true;
                Status = failed.Statements is { Count: > 1 } ran
                    ? Strings.Format(Strings.WorkspaceStatementFailed, ran.Count, failed.ErrorMessage)
                    : Strings.Format(Strings.WorkspaceFailed, failed.ErrorMessage);
                return;
            }

            var summary = result.Value;
            AddResults(summary);
            Status = SelectedResult is { } first
                ? Strings.Format(Strings.WorkspaceRowsReturned, first.Rows.Count, summary.DurationMilliseconds)
                : summary.RowsAffected is { } affected
                    ? Strings.Format(Strings.WorkspaceRowsAffected, affected, summary.DurationMilliseconds)
                    : Strings.Format(Strings.WorkspaceCompleted, summary.DurationMilliseconds);
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task CloseAsync()
    {
        if (ExecuteCommand.IsRunning)
        {
            ExecuteCommand.Cancel();
        }

        var result = await _useCases.RunAsync<ICloseSessionUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, CancellationToken.None));

        // A session that is already gone (closed elsewhere or failed) still leaves the workspace.
        if (result.IsFailure && result.Error.Category != ErrorCategory.NotFound)
        {
            StatusIsError = true;
            Status = Strings.Format(Strings.WorkspaceCloseFailed, result.Error.Message);
            return;
        }

        _host.Close(this);
    }
}

/// <summary>One property of the selected object.</summary>
/// <param name="Name">Property name.</param>
/// <param name="Value">Property value.</param>
public sealed record PropertyItemViewModel(string Name, string Value);
