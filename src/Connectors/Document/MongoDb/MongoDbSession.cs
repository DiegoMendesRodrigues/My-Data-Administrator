using MongoDB.Driver;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>One MongoDB client. The driver is asynchronous and thread-safe; there are no transactions in this connector.</summary>
internal sealed class MongoDbSession(IMongoClient client, string? database, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, MongoDbErrors.Unsupported)
{
    public IMongoClient Client => client;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public string? Database => database;

    protected override ValueTask CloseAsync()
    {
        client.Dispose();
        return ValueTask.CompletedTask;
    }
}
