using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Items;

/// <summary>One action on a database, collection, view or index (ADR-MDA-096): form, preview, confirmation.</summary>
public sealed partial class ContainerEditViewModel : ItemEditViewModel
{
    private readonly string _objectId;

    internal ContainerEditViewModel(
        SessionWorkspaceViewModel workspace, ContainerActionKind kind, string objectId, string name, Func<Task> saved)
        : base(workspace, name.Length == 0 ? LabelOf(kind, workspace.Profile.ConnectorId) : $"{LabelOf(kind, workspace.Profile.ConnectorId)} — {name}", saved)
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
        or ContainerActionKind.CreateView or ContainerActionKind.RenameContainer or ContainerActionKind.CreateSchema;

    /// <summary>Whether a definition is asked.</summary>
    public bool ShowsDefinition => Kind switch
    {
        ContainerActionKind.CreateDatabase => Workspace.Profile.ConnectorId is "mongodb" or "ferretdb" or "couchbase" or "cassandra",
        ContainerActionKind.CreateContainer => Workspace.Profile.ConnectorId is "cassandra" or "dynamodb" or "cosmosdb",
        ContainerActionKind.CreateIndex or ContainerActionKind.CreateView or ContainerActionKind.EditView
            or ContainerActionKind.EditValidator or ContainerActionKind.AlterContainer => true,
        _ => false,
    };

    /// <summary>Whether there is anything to fill in before the review.</summary>
    public bool ShowsReview => ShowsName || ShowsDefinition;

    /// <summary>Height of the definition box: a name takes one line.</summary>
    public double DefinitionHeight => Kind == ContainerActionKind.CreateDatabase ? 60 : 280;

    /// <summary>Label.</summary>
    public string NameLabel => Strings.ContainerNameLabel;

    /// <summary>Label.</summary>
    public string DefinitionLabel => Kind == ContainerActionKind.CreateDatabase && Workspace.Profile.ConnectorId is "mongodb" or "ferretdb"
        ? Strings.ContainerFirstCollectionLabel
        : Strings.ContainerDefinitionLabel;

    /// <summary>Label.</summary>
    public string ReviewText => Strings.ItemReview;

    partial void OnNameChanged(string value) => DropConfirmation();

    partial void OnDefinitionChanged(string value) => DropConfirmation();

    /// <summary>The name of an action, as in the menus.</summary>
    public static string LabelOf(ContainerActionKind kind, string? connector = null) => (kind switch
    {
        ContainerActionKind.CreateDatabase when connector == "cassandra" => Strings.ContainerNewKeyspaceMenu,
        ContainerActionKind.DropDatabase when connector == "cassandra" => Strings.ContainerDropKeyspaceMenu,
        ContainerActionKind.CreateContainer when connector is "cassandra" or "dynamodb" => Strings.ContainerNewTableMenu,
        ContainerActionKind.DropContainer when connector is "cassandra" or "dynamodb" => Strings.ContainerDropTableMenu,
        ContainerActionKind.CreateContainer when connector == "cosmosdb" => Strings.ContainerNewContainerMenu,
        ContainerActionKind.DropContainer when connector == "cosmosdb" => Strings.ContainerDropContainerMenu,
        ContainerActionKind.AlterContainer => Strings.ContainerAlterMenu,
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
        ContainerActionKind.CreateSchema => Strings.ContainerNewScopeMenu,
        ContainerActionKind.DropSchema => Strings.ContainerDropScopeMenu,
        _ => Strings.ContainerEmptyMenu,
    }).TrimEnd('.', '…');

    /// <inheritdoc />
    public override async Task LoadAsync()
    {
        DropConfirmation();
        if (Kind is ContainerActionKind.EditView or ContainerActionKind.EditValidator
            || (Kind == ContainerActionKind.AlterContainer && Workspace.Profile.ConnectorId == "cosmosdb"))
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
        else if (Kind is ContainerActionKind.CreateIndex or ContainerActionKind.CreateView or ContainerActionKind.AlterContainer
            || (Kind == ContainerActionKind.CreateDatabase && Workspace.Profile.ConnectorId is "couchbase" or "cassandra")
            || (Kind == ContainerActionKind.CreateContainer && Workspace.Profile.ConnectorId is "cassandra" or "dynamodb" or "cosmosdb"))
        {
            Definition = Kind == ContainerActionKind.AlterContainer && _objectId.StartsWith("catalog/", StringComparison.Ordinal)
                ? Template(ContainerActionKind.CreateDatabase, Workspace.Profile.ConnectorId)
                : Template(Kind, Workspace.Profile.ConnectorId);
        }
        else if (!ShowsReview)
        {
            await ReviewAsync();
        }
    }

    // A starting point in the shape each server takes.
    private static string Template(ContainerActionKind kind, string connector) => (kind, connector) switch
    {
        (ContainerActionKind.CreateDatabase, "cassandra") => "{ \"class\": \"SimpleStrategy\", \"replication_factor\": 1 }",
        (ContainerActionKind.CreateDatabase, _) => "{ \"ramQuotaMB\": 100 }",
        (ContainerActionKind.CreateContainer, "cosmosdb") => "{\n  \"partition_key\": \"/pk\",\n  \"throughput\": 400\n}",
        (ContainerActionKind.CreateContainer, "dynamodb") => "{\n  \"partition_key\": { \"name\": \"id\", \"type\": \"S\" }\n}",
        (ContainerActionKind.AlterContainer, "dynamodb") => "{\n  \"ttl\": { \"attribute\": \"expires_at\", \"enabled\": true }\n}",
        (ContainerActionKind.CreateIndex, "dynamodb") => "{\n  \"name\": \"by_field\",\n  \"partition_key\": { \"name\": \"field\", \"type\": \"S\" }\n}",
        (ContainerActionKind.CreateContainer, _) => "{\n  \"columns\": { \"id\": \"uuid\", \"name\": \"text\" },\n  \"partition_key\": [ \"id\" ],\n  \"clustering_key\": []\n}",
        (ContainerActionKind.AlterContainer, _) => "{\n  \"add\": { \"new_column\": \"text\" }\n}",
        (ContainerActionKind.CreateIndex, "cassandra") => "{\n  \"name\": \"by_column\",\n  \"column\": \"name\"\n}",
        (ContainerActionKind.CreateIndex, "couchbase") => "{\n  \"name\": \"by_field\",\n  \"fields\": [ \"field\" ]\n}",
        (ContainerActionKind.CreateIndex, "couchdb") => "{\n  \"index\": { \"fields\": [ \"field\" ] },\n  \"name\": \"by_field\"\n}",
        (ContainerActionKind.CreateIndex, _) => "{\n  \"keys\": { \"field\": 1 },\n  \"unique\": false\n}",
        (_, "couchdb") => "{\n  \"views\": {\n    \"all\": { \"map\": \"function (doc) { emit(doc._id, null); }\" }\n  }\n}",
        _ => "{\n  \"viewOn\": \"\",\n  \"pipeline\": [ { \"$match\": {} } ]\n}",
    };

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
