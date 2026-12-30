using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Couchbase;

/// <summary>Scopes, collections, indexes and documents against a disposable cluster with the bucket <c>mda</c> (ADR-MDA-100).</summary>
public sealed class CouchbaseWriteTests : IAsyncLifetime
{
    private readonly CouchbaseConnector _connector = new(TimeProvider.System);
    private readonly string _scope = "w" + Guid.NewGuid().ToString("N")[..12];
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Items => $"table/mda/{_scope}/items";

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHBASE", "Couchbase writes").Split(';');
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], "mda", parts[1], new SecretLease(parts[2].ToCharArray()), false, false, TimeSpan.FromSeconds(15), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
        await DoAsync(ContainerActionKind.CreateSchema, "catalog/mda", _scope);
        await DoAsync(ContainerActionKind.CreateContainer, "schema/mda/" + _scope, "items");
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _connector.ContainerAdmin.ApplyAsync(_session, new ContainerAction(ContainerActionKind.DropSchema, "schema/mda/" + _scope), CancellationToken.None);
            await _session.DisposeAsync();
        }
    }

    private async Task DoAsync(ContainerActionKind kind, string objectId, string? name = null, string? definition = null)
    {
        var result = await _connector.ContainerAdmin.ApplyAsync(
            _session!, new ContainerAction(kind, objectId) { Name = name, Definition = definition }, Ct);
        Assert.True(result.IsSuccess, $"{kind}: {result.Error?.Message}");
    }

    // The query service takes a moment to see a new collection or index.
    private static async Task<T> EventuallyAsync<T>(Func<Task<BuildingBlocks.Result<T>>> action)
    {
        for (var attempt = 0; ; attempt++)
        {
            var result = await action();
            if (result.IsSuccess)
            {
                return result.Value;
            }

            Assert.True(attempt < 30, result.Error?.Message);
            await Task.Delay(1000, Ct);
        }
    }

    [Fact]
    public async Task Document_IsInsertedChangedAndRemoved_AndAnOldCasIsAConflict()
    {
        var editor = _connector.DocumentEditor;
        var insert = new DocumentChange(DocumentChangeKind.Insert, null, """{"_id":"a","n":1,"old":true}""");
        await EventuallyAsync(async () => await editor.ApplyAsync(_session!, Items, insert, Ct));
        var again = await editor.ApplyAsync(_session!, Items, insert, Ct);
        Assert.Equal(ItemEditErrors.RejectedCode, again.Error!.Code);

        var first = await EventuallyAsync(() => editor.ReadAsync(_session!, Items, "a", Ct));
        var changed = first.Text.Replace("\"n\": 1", "\"n\": 2", StringComparison.Ordinal);
        var updated = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Update, first.Text, changed) { Version = first.Version }, Ct);
        Assert.True(updated.IsSuccess, updated.Error?.Message);

        // The CAS that was read is now old.
        var stale = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Delete, first.Text, null) { Version = first.Version }, Ct);
        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);

        var fresh = await EventuallyAsync(() => editor.ReadAsync(_session!, Items, "a", Ct));
        Assert.Contains("\"n\": 2", fresh.Text, StringComparison.Ordinal);
        var removed = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Delete, fresh.Text, null) { Version = fresh.Version }, Ct);
        Assert.True(removed.IsSuccess, removed.Error?.Message);
    }

    [Fact]
    public async Task Index_IsCreatedListedAndRemoved()
    {
        var create = new ContainerAction(ContainerActionKind.CreateIndex, Items) { Definition = """{"name":"primary_items","primary":true}""" };
        await EventuallyAsync(async () => await _connector.ContainerAdmin.ApplyAsync(_session!, create, Ct));

        var children = await EventuallyAsync(() => _connector.MetadataProvider.GetChildrenAsync(
            _session!, new MetadataQuery(Items, Domain.Databases.DatabaseObjectKind.Index, null, 100, null), Ct));
        var index = Assert.Single(children, c => c.Name == "primary_items");

        await DoAsync(ContainerActionKind.DropIndex, index.Id);
    }
}
