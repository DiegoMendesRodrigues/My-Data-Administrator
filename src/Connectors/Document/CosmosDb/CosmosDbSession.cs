using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>One <see cref="CosmosClient"/> in Gateway mode (HTTPS only, no native component). No transactions in this read-only connector.</summary>
internal sealed class CosmosDbSession(CosmosClient client, string? database, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, CosmosDbErrors.Unsupported)
{
    public CosmosClient Client => client;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public string? Database => database;

    protected override ValueTask CloseAsync()
    {
        client.Dispose();
        return ValueTask.CompletedTask;
    }
}
