using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Preview;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Items;

/// <summary>What the user asked to do with a document.</summary>
public enum DocumentEditMode
{
    /// <summary>Change the document.</summary>
    Edit,

    /// <summary>Insert a new one.</summary>
    New,

    /// <summary>Insert a copy without its id.</summary>
    Duplicate,

    /// <summary>Remove the document.</summary>
    Delete,

    /// <summary>Create a collection in a database.</summary>
    NewCollection,

    /// <summary>Drop a collection.</summary>
    DropCollection,
}

/// <summary>Editing of one document as canonical Extended JSON (ADR-MDA-080).</summary>
public sealed partial class DocumentEditViewModel : ItemEditViewModel
{
    private const int LineLimit = 200;

    private readonly string _objectId;
    private readonly string? _documentId;
    private readonly string _name;
    private string? _original;

    internal DocumentEditViewModel(
        SessionWorkspaceViewModel workspace, string objectId, string name, string? documentId, DocumentEditMode mode, Func<Task> saved)
        : base(workspace, Strings.Format(TitleOf(mode), name), saved)
    {
        _objectId = objectId;
        _documentId = documentId;
        _name = name;
        Mode = mode;
    }

    private static string TitleOf(DocumentEditMode mode) => mode switch
    {
        DocumentEditMode.New => Strings.ItemTitleNewDocument,
        DocumentEditMode.NewCollection => Strings.ItemTitleNewCollection,
        DocumentEditMode.DropCollection => Strings.ItemTitleDropCollection,
        _ => Strings.ItemTitleDocument,
    };

    private bool IsCollection => Mode is DocumentEditMode.NewCollection or DocumentEditMode.DropCollection;

    /// <summary>What the window does.</summary>
    public DocumentEditMode Mode { get; private set; }

    /// <summary>The document.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>Whether the text can only be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFormat))]
    private bool _isTextReadOnly;

    /// <summary>Whether the review button shows.</summary>
    [ObservableProperty]
    private bool _canReview;

    /// <summary>Label.</summary>
    public string ReviewText => Mode switch
    {
        DocumentEditMode.Delete => Strings.ItemDeleteDocument,
        DocumentEditMode.NewCollection => Strings.ItemCreateCollection,
        DocumentEditMode.DropCollection => Strings.ItemDropCollection,
        _ => Strings.ItemReview,
    };

    /// <summary>Height of the text box: a name takes one line.</summary>
    public double TextHeight => IsCollection ? 36 : 300;

    /// <summary>Whether the text is a document that can be formatted.</summary>
    public bool CanFormat => !IsTextReadOnly && !IsCollection;

    /// <summary>Label.</summary>
    public string FormatText => Strings.ItemFormat;

    partial void OnTextChanged(string value) => DropConfirmation();

    /// <inheritdoc />
    public override async Task LoadAsync()
    {
        DropConfirmation();
        if (Mode == DocumentEditMode.NewCollection)
        {
            IsTextReadOnly = false;
            CanReview = true;
            return;
        }

        if (Mode == DocumentEditMode.DropCollection)
        {
            Text = _name;
            IsTextReadOnly = true;
            CanReview = true;
            await ReviewAsync();
            return;
        }

        if (Mode == DocumentEditMode.New)
        {
            Text = "{\n  \n}";
            IsTextReadOnly = false;
            CanReview = true;
            return;
        }

        CanReview = false;
        Result<DocumentSnapshot> read;
        using (var run = Operation.Begin(Strings.ItemReading))
        {
            read = await Workspace.RunAsync<IOpenDocumentUseCase, Result<DocumentSnapshot>>(
                uc => uc.ExecuteAsync(SessionId, _objectId, _documentId ?? string.Empty, run.Token));
        }

        if (read.IsFailure)
        {
            if (read.IsCancelled)
            {
                Status = Strings.ItemCancelled;
            }
            else
            {
                Fail(read.Error!);
            }

            return;
        }

        var document = read.Value;
        _original = document.Text;
        var duplicating = Mode == DocumentEditMode.Duplicate;
        Text = duplicating ? document.DuplicateText : document.Text;
        var reason = duplicating ? DocumentReadOnlyReason.None : document.ReadOnly;
        Notice = reason switch
        {
            DocumentReadOnlyReason.TooLarge => Strings.ItemReadOnlyTooLarge,
            DocumentReadOnlyReason.View => Strings.ItemReadOnlyView,
            DocumentReadOnlyReason.TimeSeries => Strings.ItemReadOnlyTimeSeries,
            _ => null,
        };
        IsTextReadOnly = reason != DocumentReadOnlyReason.None || Mode == DocumentEditMode.Delete;

        // A large document may still be removed; a view or time series takes no write at all.
        CanReview = reason == DocumentReadOnlyReason.None || (Mode == DocumentEditMode.Delete && reason == DocumentReadOnlyReason.TooLarge);
        if (Mode == DocumentEditMode.Delete && CanReview)
        {
            await ReviewAsync();
        }
    }

    [RelayCommand]
    private void Format()
    {
        if (TextFormats.Json(Text) is { } formatted)
        {
            Text = formatted;
        }
    }

    [RelayCommand]
    private async Task ReviewAsync()
    {
        DropConfirmation();
        var change = Mode switch
        {
            DocumentEditMode.Edit => new DocumentChange(DocumentChangeKind.Update, _original, Text),
            DocumentEditMode.Delete => new DocumentChange(DocumentChangeKind.Delete, _original, null),
            DocumentEditMode.NewCollection => new DocumentChange(DocumentChangeKind.CreateCollection, null, Text),
            DocumentEditMode.DropCollection => new DocumentChange(DocumentChangeKind.DropCollection, _name, null),
            _ => new DocumentChange(DocumentChangeKind.Insert, null, Text),
        };
        var request = new DocumentChangeRequest(SessionId, _objectId, change);
        var preview = await Workspace.RunAsync<IPreviewDocumentChangeUseCase, Result<DocumentPreviewDto>>(
            uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (preview.IsFailure)
        {
            Fail(preview.Error!);
            return;
        }

        var confirmed = request with { ConfirmationToken = preview.Value.Confirmation.Token };
        Ask(
            preview.Value.Confirmation,
            IsCollection
                ? [Strings.Format(Mode == DocumentEditMode.NewCollection ? Strings.ItemCreateCollectionLine : Strings.ItemDropCollectionLine, Mode == DocumentEditMode.NewCollection ? Text : _name)]
                : preview.Value.Fields.Select(Describe),
            token => Workspace.RunAsync<IApplyDocumentChangeUseCase, Result<Unit>>(uc => uc.ExecuteAsync(confirmed, token)),
            Mode is not DocumentEditMode.Edit);
    }

    private static string Describe(DocumentFieldChange field) => (field.Before, field.After) switch
    {
        (null, { } after) => Strings.Format(Strings.ItemFieldAdded, field.Field, Cut(after)),
        ({ } before, null) => Strings.Format(Strings.ItemFieldRemoved, field.Field, Cut(before)),
        var (before, after) => Strings.Format(Strings.ItemFieldChanged, field.Field, Cut(before!), Cut(after!)),
    };

    private static string Cut(string value) => value.Length <= LineLimit ? value : value[..LineLimit] + "…";
}
