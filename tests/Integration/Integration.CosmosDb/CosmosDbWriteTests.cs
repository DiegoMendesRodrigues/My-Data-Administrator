using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.CosmosDb;

/// <summary>
/// Databases, containers and items against the emulator (ADR-MDA-103), which does neither throughput nor indexing policy.
/// </summary>
public sealed class CosmosDbWriteTests : IAsyncLifetime
{
    private readonly CosmosDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mdaw" + Guid.NewGuid().ToString("N")[..12];
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Items => $"table/{_database}/items";

    public async ValueTask InitializeAsync()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COSMOSDB", "Cosmos DB writes").Split(';');
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], null, null, new SecretLease(parts[1].ToCharArray()), false, true, TimeSpan.FromSeconds(30), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
        await DoAsync(ContainerActionKind.CreateDatabase, string.Empty, _database);
        await DoAsync(ContainerActionKind.CreateContainer, "catalog/" + _database, "items", """{"partition_key":"/pk"}""");
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _connector.ContainerAdmin.ApplyAsync(_session, new ContainerAction(ContainerActionKind.DropDatabase, "catalog/" + _database), CancellationToken.None);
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
    public async Task Item_IsInsertedChangedAndRemoved()
    {
        var editor = _connector.DocumentEditor;
        var insert = new DocumentChange(DocumentChangeKind.Insert, null, """{"id":"a","pk":"x","n":1}""");
        var inserted = await editor.ApplyAsync(_session!, Items, insert, Ct);
        Assert.True(inserted.IsSuccess, inserted.Error?.Message);
        var again = await editor.ApplyAsync(_session!, Items, insert, Ct);
        Assert.Equal(ItemEditErrors.RejectedCode, again.Error!.Code);

        var key = """{"id":"a","pk":"x"}""";
        var first = await editor.ReadAsync(_session!, Items, key, Ct);
        Assert.True(first.IsSuccess, first.Error?.Message);
        var changed = first.Value.Text.Replace("\"n\": 1", "\"n\": 2", StringComparison.Ordinal);
        var updated = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Update, first.Value.Text, changed) { Version = first.Value.Version }, Ct);
        Assert.True(updated.IsSuccess, updated.Error?.Message);

        var fresh = await editor.ReadAsync(_session!, Items, key, Ct);
        Assert.Contains("\"n\": 2", fresh.Value.Text, StringComparison.Ordinal);
        var removed = await editor.ApplyAsync(_session!, Items, new DocumentChange(DocumentChangeKind.Delete, fresh.Value.Text, null) { Version = fresh.Value.Version }, Ct);
        Assert.True(removed.IsSuccess, removed.Error?.Message);
        await DoAsync(ContainerActionKind.DropContainer, Items);
    }
}
