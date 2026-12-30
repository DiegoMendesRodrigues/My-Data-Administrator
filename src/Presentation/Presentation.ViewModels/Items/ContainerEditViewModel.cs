using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Items;

/// <summary>One action on a database, collection, view or index (ADR-MDA-096): form, preview, confirmation.</summary>
public sealed partial class ContainerEditViewModel : ItemEditViewModel
{
    private readonly string _objectId;

    internal ContainerEditViewModel(
        SessionWorkspaceViewModel workspace, ContainerActionKind kind, string objectId, string name, Func<Task> saved)
        : base(workspace, name.Length == 0 ? LabelOf(kind) : $"{LabelOf(kind)} — {name}", saved)
    {
        Kind = kind;
        _objectId = objectId;
    }

    /// <summary>What the window does.</summary>
    public ContainerActionKind Kind { get; }

    /// <summary>The new name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>The JSON definition, or the first collection of a new database.</summary>
    [ObservableProperty]
    private string _definition = string.Empty;

    /// <summary>Whether a name is asked.</summary>
    public bool ShowsName => Kind is ContainerActionKind.CreateDatabase or ContainerActionKind.CreateContainer
        or ContainerActionKind.CreateView or ContainerActionKind.RenameContainer;

    /// <summary>Whether a definition is asked.</summary>
    public bool ShowsDefinition => Kind is ContainerActionKind.CreateDatabase or ContainerActionKind.CreateIndex
        or ContainerActionKind.CreateView or ContainerActionKind.EditView or ContainerActionKind.EditValidator;

    /// <summary>Whether there is anything to fill in before the review.</summary>
    public bool ShowsReview => ShowsName || ShowsDefinition;

    /// <summary>Height of the definition box: a name takes one line.</summary>
    public double DefinitionHeight => Kind == ContainerActionKind.CreateDatabase ? 36 : 280;

    /// <summary>Label.</summary>
    public string NameLabel => Strings.ContainerNameLabel;

    /// <summary>Label.</summary>
    public string DefinitionLabel => Kind == ContainerActionKind.CreateDatabase
        ? Strings.ContainerFirstCollectionLabel
        : Strings.ContainerDefinitionLabel;

    /// <summary>Label.</summary>
    public string ReviewText => Strings.ItemReview;

    partial void OnNameChanged(string value) => DropConfirmation();

    partial void OnDefinitionChanged(string value) => DropConfirmation();

    /// <summary>The name of an action, as in the menus.</summary>
    public static string LabelOf(ContainerActionKind kind) => (kind switch
    {
        ContainerActionKind.CreateDatabase => Strings.ContainerNewDatabaseMenu,
        ContainerActionKind.DropDatabase => Strings.ContainerDropDatabaseMenu,
        ContainerActionKind.CreateContainer => Strings.ItemNewCollectionMenu,
        ContainerActionKind.DropContainer => Strings.ItemDropCollectionMenu,
        ContainerActionKind.RenameContainer => Strings.ContainerRenameMenu,
        ContainerActionKind.CreateIndex => Strings.ContainerNewIndexMenu,
        ContainerActionKind.DropIndex => Strings.ContainerDropIndexMenu,
        ContainerActionKind.CreateView => Strings.ContainerNewViewMenu,
        ContainerActionKind.EditView => Strings.ContainerEditViewMenu,
        ContainerActionKind.EditValidator => Strings.ContainerValidatorMenu,
        _ => Strings.ContainerEmptyMenu,
    }).TrimEnd('.', '…');

    /// <summary>Whether the action is offered on an object of this kind; <c>null</c> is the server.</summary>
    public static bool AppliesTo(ContainerActionKind action, DatabaseObjectKind? kind) => action switch
    {
        ContainerActionKind.CreateDatabase => kind is null,
        ContainerActionKind.DropDatabase or ContainerActionKind.CreateContainer or ContainerActionKind.CreateView =>
            kind == DatabaseObjectKind.Catalog,
        ContainerActionKind.DropContainer => kind is DatabaseObjectKind.Table or DatabaseObjectKind.Collection or DatabaseObjectKind.View,
        ContainerActionKind.EditView => kind == DatabaseObjectKind.View,
        ContainerActionKind.DropIndex => kind == DatabaseObjectKind.Index,
        ContainerActionKind.EmptyContainer => kind is DatabaseObjectKind.Catalog or DatabaseObjectKind.Table or DatabaseObjectKind.Collection,
        _ => kind is DatabaseObjectKind.Table or DatabaseObjectKind.Collection,
    };

    /// <inheritdoc />
    public override async Task LoadAsync()
    {
        DropConfirmation();
        if (Kind is ContainerActionKind.EditView or ContainerActionKind.EditValidator)
        {
            var action = new ContainerAction(Kind, _objectId);
            Result<string> read;
            using (var run = Operation.Begin(Strings.ItemReading))
            {
                read = await Workspace.RunAsync<IReadContainerDefinitionUseCase, Result<string>>(
                    uc => uc.ExecuteAsync(SessionId, action, run.Token));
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

            Definition = read.Value;
        }
        else if (Kind == ContainerActionKind.CreateIndex)
        {
            Definition = "{\n  \"keys\": { \"field\": 1 },\n  \"unique\": false\n}";
        }
        else if (Kind == ContainerActionKind.CreateView)
        {
            Definition = "{\n  \"viewOn\": \"\",\n  \"pipeline\": [ { \"$match\": {} } ]\n}";
        }
        else if (!ShowsReview)
        {
            await ReviewAsync();
        }
    }

    [RelayCommand]
    private async Task ReviewAsync()
    {
        DropConfirmation();
        var action = new ContainerAction(Kind, _objectId)
        {
            Name = ShowsName ? Name.Trim() : null,
            Definition = ShowsDefinition ? Definition : null,
        };
        var request = new ContainerActionRequest(SessionId, action);
        var preview = await Workspace.RunAsync<IPreviewContainerActionUseCase, Result<ContainerPreviewDto>>(
            uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (preview.IsFailure)
        {
            Fail(preview.Error!);
            return;
        }

        var confirmed = request with { ConfirmationToken = preview.Value.Confirmation.Token };
        Ask(
            preview.Value.Confirmation,
            [preview.Value.Plan.Command, .. preview.Value.Plan.Notes.Select(Describe)],
            token => Workspace.RunAsync<IApplyContainerActionUseCase, Result<Unit>>(uc => uc.ExecuteAsync(confirmed, token)),
            Kind is not (ContainerActionKind.EditView or ContainerActionKind.EditValidator));
    }

    private static string Describe(ContainerNote note) => note switch
    {
        ContainerNote.ServerSideLogic => Strings.ContainerNoteServerSide,
        ContainerNote.MayBeSlow => Strings.ContainerNoteSlow,
        _ => Strings.ContainerNotePaid,
    };
}
