using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DynamoDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.DynamoDb;

/// <summary>Tables, indexes and items with conditions against DynamoDB Local (ADR-MDA-102).</summary>
public sealed class DynamoDbWriteTests : IAsyncLifetime
{
    private readonly DynamoDbConnector _connector = new(TimeProvider.System);
    private readonly string _table = "mdaw_" + Guid.NewGuid().ToString("N")[..16];
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Id => "table/" + _table;

    public async ValueTask InitializeAsync()
    {
        var endpoint = TestServers.ConnectionString("MDA_TEST_DYNAMODB", "DynamoDB writes");
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
        await DoAsync(ContainerActionKind.CreateContainer, string.Empty, _table, """{"partition_key":{"name":"id","type":"S"}}""");
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _connector.ContainerAdmin.ApplyAsync(_session, new ContainerAction(ContainerActionKind.DropContainer, Id), CancellationToken.None);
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
    public async Task Item_IsInsertedChangedAndRemoved_AndAChangedValueIsAConflict()
    {
        var editor = _connector.DocumentEditor;
        var insert = new DocumentChange(DocumentChangeKind.Insert, null, """{"id":{"S":"a"},"name":{"S":"ana"},"tags":{"SS":["x"]}}""");
        var inserted = await editor.ApplyAsync(_session!, Id, insert, Ct);
        Assert.True(inserted.IsSuccess, inserted.Error?.Message);
        var again = await editor.ApplyAsync(_session!, Id, insert, Ct);
        Assert.Equal(ItemEditErrors.RejectedCode, again.Error!.Code);

        // The row id comes from browsing the table.
        var command = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(Id, [new BrowseColumn("id", false, BrowseValueKind.Text)], [], [], 10, null, 0)).Value;
        var listed = await _connector.QueryExecutor.ExecuteAsync(_session!, command, null, Ct);
        var key = Assert.Single(listed.Value.ResultSets[0].RowIds!)!;

        var first = await editor.ReadAsync(_session!, Id, key, Ct);
        Assert.True(first.IsSuccess, first.Error?.Message);
        var changed = first.Value.Text.Replace("\"ana\"", "\"bia\"", StringComparison.Ordinal);
        var updated = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Update, first.Value.Text, changed), Ct);
        Assert.True(updated.IsSuccess, updated.Error?.Message);

        // The values that were read are now old.
        var stale = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Delete, first.Value.Text, null), Ct);
        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);

        var fresh = await editor.ReadAsync(_session!, Id, key, Ct);
        var removed = await editor.ApplyAsync(_session!, Id, new DocumentChange(DocumentChangeKind.Delete, fresh.Value.Text, null), Ct);
        Assert.True(removed.IsSuccess, removed.Error?.Message);
    }

    [Fact]
    public async Task GlobalIndex_AndDeletionProtection_AreSetAndRemoved()
    {
        await DoAsync(ContainerActionKind.CreateIndex, Id, definition: """{"name":"by_name","partition_key":{"name":"name","type":"S"}}""");
        var children = await _connector.MetadataProvider.GetChildrenAsync(
            _session!, new MetadataQuery(Id, DatabaseObjectKind.Index, null, 100, null), Ct);
        var index = Assert.Single(children.Value, c => c.Name == "by_name");

        await DoAsync(ContainerActionKind.DropIndex, index.Id);
        await DoAsync(ContainerActionKind.AlterContainer, Id, definition: """{"deletion_protection":true}""");
        await DoAsync(ContainerActionKind.AlterContainer, Id, definition: """{"deletion_protection":false}""");
    }
}
