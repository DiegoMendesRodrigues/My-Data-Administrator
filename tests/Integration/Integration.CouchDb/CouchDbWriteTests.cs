using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.CouchDb;

/// <summary>Documents, databases, indexes and design documents against a disposable server (ADR-MDA-099).</summary>
public sealed class CouchDbWriteTests : IAsyncLifetime
{
    private readonly CouchDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N");
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Id => "table/" + _database;

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHDB", "CouchDB writes").Split(';');
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], null, parts[1], new SecretLease(parts[2].ToCharArray()), false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
        await DoAsync(ContainerActionKind.CreateDatabase, string.Empty, _database);
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _connector.ContainerAdmin.ApplyAsync(_session, new ContainerAction(ContainerActionKind.DropDatabase, Id), CancellationToken.None);
            await _session.DisposeAsync();
        }
    }

    private async Task DoAsync(ContainerActionKind kind, string objectId, string? name = null, string? definition = null)
    {
        var result = await _connector.ContainerAdmin.ApplyAsync(
            _session!, new ContainerAction(kind, objectId) { Name = name, Definition = definition }, Ct);
        Assert.True(result.IsSuccess, $"{kind}: {result.Error?.Message}");
    }

    [Fact]
    public async Task Document_IsInsertedChangedAndRemoved_AndAnOldRevisionIsAConflict()
    {
        var editor = _connector.DocumentEditor;
        var inserted = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Insert, null, """{"_id":"a","n":1}"""), Ct);
        var again = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Insert, null, """{"_id":"a","n":1}"""), Ct);
        Assert.True(inserted.IsSuccess, inserted.Error?.Message);
        Assert.Equal(ItemEditErrors.RejectedCode, again.Error!.Code);

        var first = (await editor.ReadAsync(_session!, Id, "a", Ct)).Value;
        var changed = first.Text.Replace("\"n\": 1", "\"n\": 2", StringComparison.Ordinal);
        var updated = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Update, first.Text, changed), Ct);
        Assert.True(updated.IsSuccess, updated.Error?.Message);

        // The revision that was read is now old.
        var stale = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Delete, first.Text, null), Ct);
        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);

        var fresh = (await editor.ReadAsync(_session!, Id, "a", Ct)).Value;
        var removed = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Delete, fresh.Text, null), Ct);
        Assert.True(removed.IsSuccess, removed.Error?.Message);
    }

    [Fact]
    public async Task Index_AndDesignDocument_AreCreatedListedAndRemoved()
    {
        async Task<IReadOnlyList<Domain.Databases.DatabaseObject>> ChildrenAsync() =>
            (await _connector.MetadataProvider.GetChildrenAsync(_session!, new MetadataQuery(Id, null, null, 100, null), Ct)).Value;

        await DoAsync(ContainerActionKind.CreateIndex, Id, definition: """{"index":{"fields":["n"]},"name":"by_n"}""");
        await DoAsync(ContainerActionKind.CreateView, Id, "reports", """{"views":{"all":{"map":"function (doc) { emit(doc._id, null); }"}}}""");

        var children = await ChildrenAsync();
        var index = Assert.Single(children, c => c.Name == "by_n");
        var design = Assert.Single(children, c => c.Kind == Domain.Databases.DatabaseObjectKind.View);
        Assert.Equal("reports", design.Name);

        var read = await _connector.ContainerAdmin.ReadDefinitionAsync(_session!, new ContainerAction(ContainerActionKind.EditView, design.Id), Ct);
        await DoAsync(ContainerActionKind.EditView, design.Id, definition: read.Value.Replace("null", "1", StringComparison.Ordinal));
        await DoAsync(ContainerActionKind.DropContainer, design.Id);
        await DoAsync(ContainerActionKind.DropIndex, index.Id);

        children = await ChildrenAsync();
        Assert.DoesNotContain(children, c => c.Name is "by_n" or "reports");
    }
}
