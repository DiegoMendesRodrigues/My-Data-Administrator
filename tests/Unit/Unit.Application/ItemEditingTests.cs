using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.Application.ItemEditing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Editing one document or one key (RF-MDA-031, RF-MDA-014, ADR-MDA-080, ADR-MDA-081).</summary>
public sealed class ItemEditingTests
{
    private const string Collection = "table/shop/items";

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly FakeEditor _editor = new();

    public ItemEditingTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.DocumentEditor = _editor;
        _connector.KeyValueEditor = _editor;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IRiskEvaluator Risk => _security.GetRequiredService<IRiskEvaluator>();

    private IConfirmationTokens Tokens => _security.GetRequiredService<IConfirmationTokens>();

    private AuditRecorder Recorder => new(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance);

    private Guid Open(bool readOnly = false, bool capable = true) => _sessions.Add(
        _connector, readOnly,
        capable
            ? [new(CapabilityKeys.DocumentEdit, CapabilityState.Partial), new(CapabilityKeys.KeyEdit, CapabilityState.Partial)]
            : []).Session.Descriptor.SessionId.Value;

    private static DocumentChangeRequest Update(Guid session, string edited = "{\"_id\":1,\"name\":\"secret-new\"}") =>
        new(session, Collection, new DocumentChange(DocumentChangeKind.Update, "{\"_id\":1,\"name\":\"secret-old\"}", edited));

    private static KeyChangeRequest SetText(Guid session, string value = "secret-new") => new(
        session,
        new KeyChange(0, Encoding.UTF8.GetBytes("person:123"), KeyKind.String, KeyChangeKind.SetText)
        {
            OldValue = [1],
            NewValue = Encoding.UTF8.GetBytes(value),
        });

    private async Task<Result<Unit>> ApplyKey(KeyChangeRequest request) =>
        await new ApplyKeyChangeUseCase(_sessions, Risk, Tokens, Recorder, new QueryExecutionLimits(), _time).ExecuteAsync(request, Ct);

    private async Task<KeyChangeRequest> Confirmed(KeyChangeRequest request)
    {
        var preview = await new PreviewKeyChangeUseCase(_sessions, Risk, Tokens, Recorder).ExecuteAsync(request, Ct);
        Assert.True(preview.IsSuccess, preview.Error?.Message);
        return request with { ConfirmationToken = preview.Value.Confirmation.Token };
    }

    private async Task<Result<Unit>> ApplyDocument(DocumentChangeRequest request) =>
        await new ApplyDocumentChangeUseCase(_sessions, Risk, Tokens, Recorder, new QueryExecutionLimits(), _time).ExecuteAsync(request, Ct);

    private async Task<DocumentChangeRequest> Confirmed(DocumentChangeRequest request)
    {
        var preview = await new PreviewDocumentChangeUseCase(_sessions, Risk, Tokens, Recorder).ExecuteAsync(request, Ct);
        Assert.True(preview.IsSuccess, preview.Error?.Message);
        return request with { ConfirmationToken = preview.Value.Confirmation.Token };
    }

    private void AssertNoValuesAudited()
    {
        var recorded = string.Join(' ', _audit.Items.Select(i => System.Text.Json.JsonSerializer.Serialize(i)));
        Assert.DoesNotContain("secret", recorded, StringComparison.Ordinal);
        Assert.DoesNotContain("person:123", recorded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutConfirmation_NothingIsSent_InAnyEnvironment()
    {
        var id = Open();

        Assert.Equal("query.confirmation_required", (await ApplyKey(SetText(id))).Error!.Code);
        Assert.Equal("query.confirmation_required", (await ApplyDocument(Update(id))).Error!.Code);
        Assert.Equal(0, _editor.Sends);
    }

    [Fact]
    public async Task ConfirmedChange_IsSentOnce_AuditedByHash_AndTheTokenDoesNotWorkTwice()
    {
        var id = Open();
        var key = await Confirmed(SetText(id));
        var document = await Confirmed(Update(id));

        Assert.True((await ApplyKey(key)).IsSuccess);
        Assert.True((await ApplyDocument(document)).IsSuccess);
        Assert.Equal("query.confirmation_required", (await ApplyKey(key)).Error!.Code);

        Assert.Equal(2, _editor.Sends);
        Assert.Equal(2, _audit.Items.Count);
        Assert.All(_audit.Items, i => Assert.Equal(AuditOutcome.Succeeded, i.Outcome));
        AssertNoValuesAudited();
    }

    private Guid OpenContainers(bool readOnly = false, params string[] capabilities) => _sessions.Add(
        _connector, readOnly, [.. capabilities.Select(c => new CapabilityDescriptor(c, CapabilityState.Partial))])
        .Session.Descriptor.SessionId.Value;

    private static ContainerActionRequest Drop(Guid session) =>
        new(session, new ContainerAction(ContainerActionKind.DropContainer, "table/shop/items"));

    private async Task<Result<Unit>> ApplyContainer(ContainerActionRequest request) =>
        await new ApplyContainerActionUseCase(_sessions, Risk, Tokens, Recorder, new QueryExecutionLimits(), _time).ExecuteAsync(request, Ct);

    private Task<Result<ContainerPreviewDto>> PreviewContainer(ContainerActionRequest request) =>
        new PreviewContainerActionUseCase(_sessions, Risk, Tokens, Recorder).ExecuteAsync(request, Ct);

    [Fact]
    public async Task DroppingACollection_IsDestructive_Confirmed_AndAuditedAsSuch()
    {
        var admin = new FakeContainerAdmin();
        _connector.ContainerAdmin = admin;
        var drop = Drop(OpenContainers(capabilities: CapabilityKeys.ContainerAdmin));

        Assert.Equal("query.confirmation_required", (await ApplyContainer(drop)).Error!.Code);
        var preview = await PreviewContainer(drop);
        Assert.True(preview.Value.Destructive);
        Assert.True((await ApplyContainer(drop with { ConfirmationToken = preview.Value.Confirmation.Token })).IsSuccess);

        Assert.Equal(1, admin.Sends);
        Assert.Equal("data.collection_drop", Assert.Single(_audit.Items).Operation);
        AssertNoValuesAudited();
    }

    [Fact]
    public async Task ContainerAndIndexActions_NeedTheirOwnCapability()
    {
        var admin = new FakeContainerAdmin();
        _connector.ContainerAdmin = admin;
        var id = OpenContainers(capabilities: CapabilityKeys.ContainerAdmin);
        var index = new ContainerActionRequest(id, new ContainerAction(ContainerActionKind.CreateIndex, "table/shop/items"));

        Assert.True((await PreviewContainer(index)).IsFailure);
        Assert.True((await ApplyContainer(index)).IsFailure);
        Assert.Equal(0, admin.Sends);
    }

    [Fact]
    public async Task ContainerAction_OnAReadOnlyProfile_IsBlockedAndAudited()
    {
        var admin = new FakeContainerAdmin();
        _connector.ContainerAdmin = admin;

        var result = await ApplyContainer(Drop(OpenContainers(readOnly: true, CapabilityKeys.ContainerAdmin)));

        Assert.True(result.IsFailure);
        Assert.Equal(0, admin.Sends);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ContainerAction_ThatFailsAfterTheSend_IsUnknown_AndNeverRepeated()
    {
        var admin = new FakeContainerAdmin { Fails = true };
        _connector.ContainerAdmin = admin;
        var drop = Drop(OpenContainers(capabilities: CapabilityKeys.ContainerAdmin));
        var preview = await PreviewContainer(drop);

        var result = await ApplyContainer(drop with { ConfirmationToken = preview.Value.Confirmation.Token });

        Assert.Equal(ItemEditErrors.ResultUnknownCode, result.Error!.Code);
        Assert.Equal(1, admin.Sends);
    }

    [Fact]
    public void WriteSupport_ComesFromTheCapabilities_AndIsEmptyOnReadOnly()
    {
        _connector.ContainerAdmin = new FakeContainerAdmin();
        var writable = OpenContainers(capabilities: CapabilityKeys.IndexAdmin);
        var readOnly = OpenContainers(readOnly: true, CapabilityKeys.IndexAdmin);
        var support = new ItemWriteSupportUseCase(_sessions);

        Assert.Equal([ContainerActionKind.CreateIndex, ContainerActionKind.DropIndex], support.Execute(writable).Containers.Order());
        Assert.False(support.Execute(writable).Documents);
        Assert.Empty(support.Execute(readOnly).Containers);
    }

    private sealed class FakeContainerAdmin : IContainerAdminProvider
    {
        public int Sends { get; private set; }

        public bool Fails { get; init; }

        public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>(Enum.GetValues<ContainerActionKind>());

        public Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken) =>
            Task.FromResult<Result<string>>("{}");

        public Result<ContainerPlan> Plan(ContainerAction action) => new ContainerPlan("{}", []);

        public Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
        {
            Sends++;
            return Fails ? throw new InvalidOperationException("secret") : Task.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    [Fact]
    public async Task AConfirmation_DoesNotServeAnotherChange()
    {
        var id = Open();
        var key = await Confirmed(SetText(id));
        var document = await Confirmed(Update(id));

        var otherKey = key with { Change = key.Change with { NewValue = [9] } };
        var otherDocument = Update(id, "{\"_id\":1,\"name\":\"other\"}") with { ConfirmationToken = document.ConfirmationToken };

        Assert.Equal("query.confirmation_required", (await ApplyKey(otherKey)).Error!.Code);
        Assert.Equal("query.confirmation_required", (await ApplyDocument(otherDocument)).Error!.Code);
        Assert.Equal(0, _editor.Sends);
    }

    [Fact]
    public async Task ReadOnlyProfile_IsBlockedAndRecorded_BeforeAnyToken()
    {
        var id = Open(readOnly: true);

        var key = await new PreviewKeyChangeUseCase(_sessions, Risk, Tokens, Recorder).ExecuteAsync(SetText(id), Ct);
        var document = await ApplyDocument(Update(id) with { ConfirmationToken = "anything" });

        Assert.True(key.IsFailure);
        Assert.True(document.IsFailure);
        Assert.Equal(0, _editor.Sends);
        Assert.Equal(2, _audit.Items.Count);
        Assert.All(_audit.Items, i => Assert.Equal(AuditOutcome.Blocked, i.Outcome));
        AssertNoValuesAudited();
    }

    [Fact]
    public async Task WithoutTheCapability_NothingIsRead()
    {
        var id = Open(capable: false);

        var key = await new OpenKeyUseCase(_sessions, new QueryExecutionLimits(), _time).ExecuteAsync(id, 0, [1], null, Ct);
        var document = await new OpenDocumentUseCase(_sessions, new QueryExecutionLimits(), _time).ExecuteAsync(id, Collection, "{\"_id\":1}", Ct);

        Assert.True(key.IsFailure);
        Assert.True(document.IsFailure);
        Assert.Equal(0, _editor.Reads);
    }

    [Fact]
    public async Task AnExceptionWhileSending_IsAnUnknownResult_AndIsNotRepeated()
    {
        var id = Open();
        var request = await Confirmed(SetText(id));
        _editor.OnSend = () => throw new TimeoutException("connection lost");

        var result = await ApplyKey(request);

        Assert.Equal(ItemEditErrors.ResultUnknownCode, result.Error!.Code);
        Assert.Equal(1, _editor.Sends);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Theory]
    [InlineData(KeyChangeKind.DeleteKey, 0L, true, true)]
    [InlineData(KeyChangeKind.SetRemove, 1L, true, true)]
    [InlineData(KeyChangeKind.SetRemove, 2L, true, false)]
    [InlineData(KeyChangeKind.SetAdd, 1L, false, false)]
    public async Task Preview_SaysWhatIsDestructive_AndWhenTheKeyDisappears(KeyChangeKind kind, long length, bool destructive, bool disappears)
    {
        var change = new KeyChange(0, [1], KeyKind.Set, kind) { OldValue = [2], NewValue = [3], Length = length };

        var preview = await new PreviewKeyChangeUseCase(_sessions, Risk, Tokens, Recorder)
            .ExecuteAsync(new KeyChangeRequest(Open(), change), Ct);

        Assert.Equal((destructive, disappears), (preview.Value.Destructive, preview.Value.KeyDisappears));
    }

    [Fact]
    public void Validate_RefusesIncompleteTooLargeAndTheMiddleOfAVeryLongList()
    {
        var remove = new KeyChange(0, [1], KeyKind.List, KeyChangeKind.ListRemove)
        {
            Index = 5,
            Length = 10,
            OldValue = [1],
            Previous = [2],
            Next = [3],
        };

        Assert.Null(KeyWrites.Validate(remove));
        Assert.NotNull(KeyWrites.Validate(remove with { Next = null }));
        Assert.NotNull(KeyWrites.Validate(remove with { Length = 200_000 }));
        Assert.Null(KeyWrites.Validate(remove with { Index = 199_999, Length = 200_000, Next = null }));
        Assert.Equal("edit.value_too_large", KeyWrites.Validate(remove with { OldValue = new byte[KeyWrites.MaxValueBytes + 1] })!.Code);
        Assert.NotNull(KeyWrites.Validate(new KeyChange(0, [1], KeyKind.String, KeyChangeKind.SetExpiry) { TtlSeconds = 0 }));
    }

    private sealed class FakeEditor : IDocumentEditProvider, IKeyValueEditProvider
    {
        public int Reads { get; private set; }

        public int Sends { get; private set; }

        public Func<Result<Unit>> OnSend { get; set; } = () => Unit.Value;

        public Task<Result<DocumentSnapshot>> ReadAsync(IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Result<DocumentSnapshot>.Success(new DocumentSnapshot("{}", "{}", DocumentReadOnlyReason.None)));
        }

        public Result<IReadOnlyList<DocumentFieldChange>> Compare(DocumentChange change) =>
            Result<IReadOnlyList<DocumentFieldChange>>.Success([new DocumentFieldChange("name", "\"secret-old\"", "\"secret-new\"")]);

        public Task<Result<Unit>> ApplyAsync(IDatabaseSession session, string objectId, DocumentChange change, CancellationToken cancellationToken) => Send();

        public Task<Result<KeySnapshot>> ReadAsync(
            IDatabaseSession session, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Result<KeySnapshot>.Success(new KeySnapshot(database, key, KeyKind.String, null, 0, [], [])));
        }

        public Task<Result<Unit>> ApplyAsync(IDatabaseSession session, KeyChange change, CancellationToken cancellationToken) => Send();

        private Task<Result<Unit>> Send()
        {
            Sends++;
            return Task.FromResult(OnSend());
        }
    }
}
