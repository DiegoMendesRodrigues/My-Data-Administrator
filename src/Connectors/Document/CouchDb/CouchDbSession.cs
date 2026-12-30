using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>One HTTP client with the credentials of the profile. There are no transactions in this read-only connector.</summary>
internal sealed class CouchDbSession(HttpClient client, string? database, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, CouchDbErrors.Unsupported)
{
    public HttpClient Client => client;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public string? Database => database;

    protected override ValueTask CloseAsync()
    {
        client.Dispose();
        return ValueTask.CompletedTask;
    }
}
