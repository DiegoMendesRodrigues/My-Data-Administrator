using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Items;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

internal sealed partial class FakeBackend :
    IOpenDocumentUseCase, IPreviewDocumentChangeUseCase, IApplyDocumentChangeUseCase,
    IOpenKeyUseCase, IPreviewKeyChangeUseCase, IApplyKeyChangeUseCase, IItemWriteSupportUseCase
{
    public ItemWriteSupportDto WriteSupport { get; set; } = ItemWriteSupportDto.None;

    ItemWriteSupportDto IItemWriteSupportUseCase.Execute(Guid sessionId) => WriteSupport;

    public List<KeyChangeRequest> KeyApplies { get; } = [];

    public List<DocumentChangeRequest> DocumentApplies { get; } = [];

    public Result<Unit> ItemApplyResult { get; set; } = Unit.Value;

    public KeySnapshot Key { get; set; } = new(
        0, "queue"u8.ToArray(), KeyKind.List, TimeSpan.FromSeconds(60), 3, null,
        [new(0, null, "a"u8.ToArray(), null, false), new(1, null, "b"u8.ToArray(), null, false), new(2, null, "c"u8.ToArray(), null, false)]);

    private static ConfirmationRequestDto Question(bool destructive) =>
        new("item-token", "db0", "Write", destructive, false, DateTimeOffset.UnixEpoch);

    Task<Result<DocumentSnapshot>> IOpenDocumentUseCase.ExecuteAsync(Guid sessionId, string objectId, string documentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<DocumentSnapshot>.Success(new DocumentSnapshot("{\"_id\":1,\"a\":1}", "{\"a\":1}", DocumentReadOnlyReason.None)));

    Task<Result<DocumentPreviewDto>> IPreviewDocumentChangeUseCase.ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<DocumentPreviewDto>.Success(new DocumentPreviewDto([new("a", "1", "2")], false, Question(false))));

    Task<Result<Unit>> IApplyDocumentChangeUseCase.ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken)
    {
        DocumentApplies.Add(request);
        return Task.FromResult(ItemApplyResult);
    }

    Task<Result<KeySnapshot>> IOpenKeyUseCase.ExecuteAsync(Guid sessionId, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
        Task.FromResult(Result<KeySnapshot>.Success(Key));

    Task<Result<KeyPreviewDto>> IPreviewKeyChangeUseCase.ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<KeyPreviewDto>.Success(new KeyPreviewDto(true, false, Question(true))));

    Task<Result<Unit>> IApplyKeyChangeUseCase.ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken)
    {
        KeyApplies.Add(request);
        return Task.FromResult(ItemApplyResult);
    }
}

/// <summary>The window that edits one document or key (ADR-MDA-080, ADR-MDA-081).</summary>
public sealed class ItemEditViewModelTests
{
    private static async Task<(FakeBackend Backend, SessionWorkspaceViewModel Workspace)> OpenAsync(string connector, bool readOnly = false)
    {
        // What the real use case says for these connectors is tested in Unit.Application.
        var backend = new FakeBackend
        {
            WriteSupport = readOnly
                ? ItemWriteSupportDto.None
                : new ItemWriteSupportDto(connector == "mongodb", connector == "redis", new HashSet<ContainerActionKind>()),
        };
        backend.Connections.Add(ShellAndPagesTests.Dto("Dados", readOnly) with { ConnectorId = connector });
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        return (backend, Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage));
    }

    private static KeyEditViewModel Key(SessionWorkspaceViewModel workspace, KeyEditMode mode = KeyEditMode.Edit) =>
        new(workspace, 0, "queue"u8.ToArray(), "queue", mode, () => Task.CompletedTask);

    [Fact]
    public async Task ListItem_IsRemovedByPosition_WithItsNeighbours_OnlyAfterConfirmation()
    {
        var (backend, workspace) = await OpenAsync("redis");
        var model = Key(workspace);
        await model.LoadAsync();
        model.SelectedItem = model.Items[1];

        await model.RemoveItemCommand.ExecuteAsync(null);
        Assert.True(model.HasConfirmation);
        Assert.Empty(backend.KeyApplies);

        await model.ConfirmCommand.ExecuteAsync(null);

        var sent = Assert.Single(backend.KeyApplies);
        Assert.Equal("item-token", sent.ConfirmationToken);
        Assert.Equal((KeyChangeKind.ListRemove, 1L, 3L), (sent.Change.Kind, sent.Change.Index!.Value, sent.Change.Length!.Value));
        Assert.Equal(("a", "b", "c"), (Text(sent.Change.Previous), Text(sent.Change.OldValue), Text(sent.Change.Next)));
        Assert.False(model.StatusIsError);
    }

    [Fact]
    public async Task ChangingWhatIsTyped_DropsTheConfirmation()
    {
        var (backend, workspace) = await OpenAsync("redis");
        var model = Key(workspace);
        await model.LoadAsync();
        model.ItemText = "d";
        await model.PushTailCommand.ExecuteAsync(null);
        Assert.True(model.HasConfirmation);

        model.ItemText = "e";

        Assert.False(model.HasConfirmation);
        await model.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(backend.KeyApplies);
    }

    [Fact]
    public async Task AConflict_OffersToReadAgain()
    {
        var (backend, workspace) = await OpenAsync("mongodb");
        backend.ItemApplyResult = ItemEditErrors.Conflict;
        var model = new DocumentEditViewModel(workspace, "table/shop/items", "items", "{\"_id\":1}", DocumentEditMode.Edit, () => Task.CompletedTask);
        await model.LoadAsync();
        model.Text = "{\"_id\":1,\"a\":2}";

        await model.ReviewCommand.ExecuteAsync(null);
        await model.ConfirmCommand.ExecuteAsync(null);

        Assert.True(model.StatusIsError);
        Assert.True(model.CanReload);
        Assert.Equal("{\"_id\":1,\"a\":1}", Assert.Single(backend.DocumentApplies).Change.Original);
        await model.ReloadCommand.ExecuteAsync(null);
        Assert.False(model.CanReload);
        Assert.Null(model.Status);
    }

    [Theory]
    [InlineData("redis", false, true)]
    [InlineData("redis", true, false)]
    public async Task TheSessionSupport_DecidesWhetherKeysCanBeEdited(string connector, bool readOnly, bool offered)
    {
        var (_, workspace) = await OpenAsync(connector, readOnly);

        Assert.Equal(offered, workspace.CanEditKeys);
        Assert.False(workspace.CanEditDocuments);
    }

    private static string Text(byte[]? value) => Encoding.UTF8.GetString(value!);
}
