using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Cassandra;

/// <summary>Keyspaces, tables, indexes and rows with lightweight transactions against a disposable node (ADR-MDA-101).</summary>
public sealed class CassandraWriteTests : IAsyncLifetime
{
    private readonly CassandraConnector _connector = new(TimeProvider.System);
    private readonly string _keyspace = "mdaw_" + Guid.NewGuid().ToString("N")[..16];
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Items => $"table/{_keyspace}/Items";

    public async ValueTask InitializeAsync()
    {
        var server = TestServers.ConnectionString("MDA_TEST_CASSANDRA", "Cassandra writes").Split(';');
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(server[0], null, server[1], new SecretLease(server[2].ToCharArray()), false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
        await DoAsync(ContainerActionKind.CreateDatabase, string.Empty, _keyspace, """{"class":"SimpleStrategy","replication_factor":1}""");
        await DoAsync(
            ContainerActionKind.CreateContainer, "catalog/" + _keyspace, "Items",
            """{"columns":{"id":"int","at":"timestamp","Name":"text","tags":"set<text>"},"partition_key":["id"],"clustering_key":["at"]}""");
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _connector.ContainerAdmin.ApplyAsync(_session, new ContainerAction(ContainerActionKind.DropDatabase, "catalog/" + _keyspace), CancellationToken.None);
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
    public async Task Row_IsInsertedChangedAndRemoved_AndAChangedValueIsAConflict()
    {
        var editor = _connector.DocumentEditor;
        var insert = new DocumentChange(DocumentChangeKind.Insert, null, """{"id":1,"at":"2026-01-02 03:04:05.000Z","Name":"ana","tags":["a"]}""");
        var inserted = await editor.ApplyAsync(_session!, Items, insert, Ct);
        Assert.True(inserted.IsSuccess, inserted.Error?.Message);
        var again = await editor.ApplyAsync(_session!, Items, insert, Ct);
        Assert.Equal(ItemEditErrors.RejectedCode, again.Error!.Code);

        // The row id comes from the result of a query.
        var listed = await _connector.QueryExecutor.ExecuteAsync(
            _session!, new DatabaseCommand($"SELECT * FROM {_keyspace}.\"Items\"", new Dictionary<string, object?>(), 30, true), null, Ct);
        var id = Assert.Single(listed.Value.ResultSets[0].RowIds!)!;

        var first = await editor.ReadAsync(_session!, Items, id, Ct);
        Assert.True(first.IsSuccess, first.Error?.Message);
        var changed = first.Value.Text.Replace("\"ana\"", "\"bia\"", StringComparison.Ordinal);
        var updated = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Update, first.Value.Text, changed), Ct);
        Assert.True(updated.IsSuccess, updated.Error?.Message);

        // The values that were read are now old.
        var stale = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Delete, first.Value.Text, null), Ct);
        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);

        var fresh = await editor.ReadAsync(_session!, Items, id, Ct);
        var removed = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Delete, fresh.Value.Text, null), Ct);
        Assert.True(removed.IsSuccess, removed.Error?.Message);
    }

    [Fact]
    public async Task TableAndIndex_AreAlteredTruncatedAndRemoved()
    {
        await DoAsync(ContainerActionKind.AlterContainer, Items, definition: """{"add":{"extra":"int","more":"text"}}""");
        await DoAsync(ContainerActionKind.AlterContainer, Items, definition: """{"drop":["extra"]}""");
        await DoAsync(ContainerActionKind.CreateIndex, Items, definition: """{"name":"by_more","column":"more"}""");
        await DoAsync(ContainerActionKind.DropIndex, Items + "/index/by_more");
        await DoAsync(ContainerActionKind.EmptyContainer, Items);
        await DoAsync(ContainerActionKind.DropContainer, Items);
    }
}
